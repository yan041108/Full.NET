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
  await createCronSchedule(request, token, origin, definition.id, '@hourly');
  await createCronSchedule(request, token, origin, definition.id, '@daily');

  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-schedules');
  const view = page.locator('.host-job-schedules-view');
  await expect(view.getByRole('heading', { name: /任务计划/, level: 1 })).toBeVisible({
    timeout: 15_000
  });

  await view.getByTestId('host-job-schedules-filter-search').fill(definition.displayName);
  await view.getByTestId('host-job-schedules-apply-filters').click();

  const row = view.locator('.host-job-schedules-list li').filter({
    hasText: definition.displayName
  });
  await expect(row).toHaveCount(2, { timeout: 15_000 });
  const checkboxes = row.getByTestId('host-job-schedules-select');
  await checkboxes.first().click();
  await view.getByTestId('host-job-schedules-batch-pause').click();
  await expect(page.locator('.el-message--success')).toContainText('已暂停 1/1 个计划');
  await expect(row.getByTestId('host-job-schedules-resume')).toHaveCount(1);

  // 已暂停的计划再次暂停会逐项失败。每轮都从读回的新版本重新勾选。
  for (const [action, severity, summary] of [
    ['pause', 'warning', '已暂停 1/2 个计划，1 个失败'],
    ['pause', 'error', '已暂停 0/2 个计划，2 个失败'],
    ['resume', 'success', '已恢复 2/2 个计划']
  ]) {
    await checkboxes.first().click();
    await checkboxes.last().click();
    await view.getByTestId('host-job-schedules-batch-' + action).click();
    await expect(page.locator('.el-message--' + severity).filter({ hasText: summary })).toBeVisible();
    await expect(row.getByTestId(action === 'pause' ? 'host-job-schedules-resume' : 'host-job-schedules-pause')).toHaveCount(2);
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
  const row = view.locator('.host-job-schedules-list li').filter({ hasText: definition.displayName });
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
