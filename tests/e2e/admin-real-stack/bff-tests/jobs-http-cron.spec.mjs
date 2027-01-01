import { randomUUID } from 'node:crypto';
import { expect, test } from '@playwright/test';

test('真实 Vue 创建 HTTP 任务，通过秒级 Cron 派发并在执行历史核对结果', async ({ page }) => {
  const target = process.env.FULLNET_BFF_JOBS_HTTP_URL;
  const expected = process.env.FULLNET_BFF_JOBS_HTTP_STATUS;
  expect(target).toMatch(/^http:\/\/127\.0\.0\.1:\d+\/job$/);
  expect(['succeeded', 'failed']).toContain(expected);
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.goto('/');
  await page.getByTestId('login-oidc-center').click();
  await page.locator('input[name="username"]').fill('admin');
  await page.locator('input[name="password"]').fill(process.env.FULLNET_BFF_UI_PASSWORD);
  await page.locator('button[type="submit"]').first().click();
  await expect(page.locator('#main-content')).toBeVisible({ timeout: 60_000 });

  const name = 'e2e.http.' + randomUUID().slice(0, 8);
  const jobs = '/api/v1/jobs';
  const waitForPost = route => page.waitForResponse(response =>
    response.request().method() === 'POST' && new URL(response.url()).pathname === jobs + route);
  await page.goto('/#/jobs/host-definitions');
  await page.getByTestId('host-jobs-action-create').click();
  const form = page.getByTestId('host-jobs-editor-form');
  const chooseOption = async (label, option) => {
    await form.locator('.el-form-item').filter({ has: page.getByText(label, { exact: true }) }).locator('.el-select').click();
    await page.getByRole('option', { name: option, exact: true }).click();
  };
  await form.getByLabel('任务键', { exact: true }).fill(name);
  await form.getByLabel('显示名称', { exact: true }).fill(name);
  await chooseOption('执行器类型', 'HTTP');
  await form.getByLabel('请求 URL', { exact: true }).fill(target);
  await chooseOption('HTTP 方法', 'POST');
  const definitionPending = waitForPost('/host-definitions');
  await page.getByTestId('host-jobs-editor-submit').click();
  const definitionResponse = await definitionPending;
  expect(definitionResponse.status()).toBe(201);
  const definition = await definitionResponse.json();
  expect(definition).toMatchObject({ jobKey: name, handlerKind: 'http', args: { url: target, method: 'POST' } });

  await page.goto('/#/jobs/host-schedules');
  await page.getByTestId('host-job-schedules-create').click();
  await page.getByTestId('host-job-schedules-definition').click();
  await page.getByRole('option', { name: `${name} · ${name} · http`, exact: true }).click();
  await page.getByTestId('host-job-schedules-cron').fill('* * * * *');
  await page.getByTestId('cron-builder-toggle').click();
  await page.getByTestId('cron-frequency').click();
  await page.getByRole('option', { name: '秒级 Cron', exact: true }).click();
  const expression = '*/5 */1 * * * *';
  await page.getByTestId('cron-seconds').fill('*/5');
  await expect(page.getByTestId('cron-result')).toHaveText(expression);
  await page.getByTestId('cron-apply').click();
  await expect(page.getByTestId('host-job-schedules-cron-preview').locator('time').first()).toBeVisible();
  await page.getByTestId('schedule-max-runs').locator('input').fill('1');
  const schedulePending = waitForPost('/host-schedules');
  await page.getByTestId('host-job-schedules-submit').click();
  const scheduleResponse = await schedulePending;
  expect(scheduleResponse.status()).toBe(201);
  const schedule = await scheduleResponse.json();
  expect(schedule).toMatchObject({ jobDefinitionId: definition.id, triggerKind: 'cron', cronExpression: expression,
    policy: { maxRuns: 1 } });
  expect(schedule.nextExecutionAtUtc).toBeTruthy();

  // 等待独立 Worker 派发，浏览器只读取执行状态和计划次数。
  let execution;
  await expect.poll(async () => {
    const response = await page.request.get(`${jobs}/host-executions?jobScheduleId=${schedule.id}`);
    expect(response.ok()).toBeTruthy();
    const result = await response.json();
    expect(result.total).toBeLessThanOrEqual(1);
    execution = result.items[0];
    return execution?.status;
  }, { timeout: 25_000 }).toBe(expected);
  expect(execution).toMatchObject({ jobDefinitionId: definition.id, jobScheduleId: schedule.id,
    triggerKind: 'cron', scheduledForUtc: schedule.nextExecutionAtUtc, attemptCount: 1 });
  expect(execution.finishedAtUtc).toBeTruthy();
  if (expected === 'failed') expect(execution.errorMessage).toBe('Loopback or link-local addresses are blocked.');
  const completed = await page.request.get(`${jobs}/host-schedules/${schedule.id}`);
  expect(completed.ok()).toBeTruthy();
  const snapshot = await completed.json();
  expect(snapshot).toMatchObject({ numberOfRuns: 1, nextExecutionAtUtc: null });
  expect(snapshot.completedAtUtc).toBeTruthy();

  await page.goto(`/#/jobs/host-executions?executionId=${execution.id}`);
  const detail = page.locator('.host-job-executions-detail');
  await expect(detail).toContainText(execution.id);
  await expect(detail).toContainText(expected === 'succeeded' ? '成功' : '失败');
});
