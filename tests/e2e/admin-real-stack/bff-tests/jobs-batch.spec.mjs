import { randomUUID } from 'node:crypto';
import { expect, test } from '@playwright/test';

test('真实会话复制任务、批量启停、取消并重跑两条任务链', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.goto('/');
  await page.getByTestId('login-oidc-center').click();
  await page.locator('input[name="username"]').fill('admin');
  await page.locator('input[name="password"]').fill(process.env.FULLNET_BFF_UI_PASSWORD);
  await page.locator('button[type="submit"]').first().click();
  await expect(page.locator('#main-content')).toBeVisible({ timeout: 60_000 });
  await page.goto('/#/jobs/host-definitions');
  const prefix = 'batch.' + randomUUID().slice(0, 8);
  const names = [prefix + '.a', prefix + '.b'];
  const row = name => page.locator('.host-jobs-view .el-table__row').filter({ hasText: name });
  const writes = [];
  page.on('response', response => {
    const path = new URL(response.url()).pathname;
    if (response.request().method() === 'POST' && /\/jobs\/host-(definitions|executions)\//.test(path)) {
      writes.push({ path, status: response.status() });
    }
  });
  const waitForPost = suffix => page.waitForResponse(response =>
    response.request().method() === 'POST' && new URL(response.url()).pathname.endsWith(suffix));
  const jobs = [];
  for (const name of names) {
    if (!jobs.length) {
      await page.getByTestId('host-jobs-action-create').click();
    } else {
      await row(names[0]).getByTestId('art-table-action-more').click();
      await page.locator('[data-testid="host-jobs-action-copy"]:visible').click();
    }
    const form = page.getByTestId('host-jobs-editor-form');
    const key = form.getByLabel('任务键', { exact: true });
    const display = form.getByLabel('显示名称', { exact: true });
    await expect(key).toHaveValue('');
    if (jobs.length) {
      await expect(display).toHaveValue(names[0]);
      await expect(form.getByTestId('host-jobs-copy-hint')).toBeVisible();
    }
    await key.fill(name);
    await display.fill(name);
    const created = waitForPost('/jobs/host-definitions');
    await page.getByTestId('host-jobs-editor-submit').click();
    const response = await created;
    expect(response.status()).toBe(201);
    const job = await response.json();
    expect(job).toMatchObject({ jobKey: name, displayName: name, isEnabled: true });
    jobs.push(job);
    await expect(form).not.toBeVisible();
    await expect(row(name)).toHaveCount(1);
  }
  expect(jobs[0].id).not.toBe(jobs[1].id);
  for (const action of ['disable', 'enable']) {
    for (const name of names) await row(name).getByTestId('jobs-mark').click();
    await page.getByTestId('jobs-' + action + '-selected').click();
    const updates = jobs.map(job => waitForPost('/host-definitions/' + job.id + '/' + action));
    await page.locator('.art-form-dialog__footer button').last().click();
    for (const [i, pending] of updates.entries()) {
      const response = await pending;
      expect(response.status()).toBe(200);
      const updated = await response.json();
      expect(updated).toMatchObject({ id: jobs[i].id, isEnabled: action === 'enable', version: jobs[i].version + 1 });
      jobs[i] = updated;
    }
    await expect(row(names[0]).getByTestId('jobs-mark').locator('input')).not.toBeChecked();
    await expect(page.getByTestId('jobs-batch-failures')).toHaveCount(0);
  }
  // 夹具只启动 API，链首步留在队列。只选择本轮返回的两个执行 ID，避免误操作其他记录。
  const ids = [];
  for (const order of [names, [...names].reverse()]) {
    await page.getByTestId('host-jobs-chain').click();
    for (const name of order) {
      await page.getByTestId('job-chain-add').click();
      await page.getByRole('option', { name: name + ' · ' + name, exact: true }).click();
    }
    const pending = waitForPost('/trigger-chain');
    await page.getByTestId('job-chain-start').click();
    const queued = await pending;
    expect(queued.status()).toBe(201);
    const run = await queued.json();
    expect(run.status).toBe('pending');
    ids.push(run.id);
    await expect(page.getByTestId('job-chain-start')).not.toBeVisible();
  }
  await page.goto('/#/jobs/host-executions');
  for (const id of ids) {
    await page.getByTestId('job-mark-run').filter({ has: page.getByRole('checkbox', { name: '选择执行 ' + id }) }).click();
  }
  await page.getByTestId('job-cancel-selected').click();
  await expect(page.getByTestId('job-batch-id')).toHaveCount(2);
  const reviewed = await page.getByTestId('job-batch-id').allTextContents();
  expect(reviewed.sort()).toEqual([...ids].sort());
  await page.getByTestId('job-batch-confirm').click();
  await expect(page.getByTestId('job-batch-result')).toContainText('已取消 2');
  await page.getByTestId('job-batch-dismiss').click();
  await page.getByTestId('job-last-batch').click();
  await expect(page.getByTestId('job-batch-confirm')).toHaveCount(0);
  await page.getByTestId('job-batch-detail').first().click();
  await expect(page.locator('.host-job-executions-detail')).toContainText('已取消');
  expect(writes.filter(item => item.path.endsWith('/cancel')).map(item => item.path).sort())
    .toEqual(ids.map(id => '/api/v1/jobs/host-executions/' + id + '/cancel').sort());
  await page.keyboard.press('Escape');
  await expect(page.locator('.host-job-executions-detail')).not.toBeVisible();
  for (const id of ids) {
    await page.getByTestId('job-mark-run').filter({ has: page.getByRole('checkbox', { name: '选择执行 ' + id, exact: true }) }).click();
  }
  await page.getByTestId('job-restart-selected').click();
  const confirm = page.getByTestId('job-batch-restart-confirm');
  await expect(confirm).toHaveText('确认重跑 2 项');
  const restartReview = page.getByTestId('job-batch-restart-review');
  await expect(restartReview.locator('ol')).toHaveCount(2);
  expect(writes).toHaveLength(8);
  const restarts = ids.map(id => waitForPost('/host-executions/' + id + '/restart'));
  await confirm.click();
  const created = [];
  for (const [index, request] of restarts.entries()) {
    const response = await request;
    expect(response.status()).toBe(200);
    const run = await response.json();
    expect(run).toMatchObject({ triggerKind: 'manual', jobScheduleId: null, status: 'pending', chainLength: 2 });
    expect(run.id).not.toBe(ids[index]);
    expect(run.chainRootId).toBe(run.id);
    created.push(run.id);
  }
  const receipt = page.getByTestId('job-batch-restart-results');
  for (const id of created) await expect(receipt).toContainText(id);
  await page.keyboard.press('Escape');
  await expect(receipt).not.toBeVisible();
  await page.getByTestId('job-last-restart-batch').click();
  await expect(confirm).toHaveCount(0);
  await receipt.locator('li').filter({ hasText: created[0] }).getByTestId('job-batch-track-restart').click();
  await expect(page.locator('.host-job-executions-detail')).toContainText(created[0]);
  expect(writes).toHaveLength(10);
});
