import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { spawn } from 'node:child_process';
import { createWriteStream, readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join } from 'node:path';
import { setTimeout as sleep } from 'node:timers/promises';
import { runPnpm, runPnpmInstall } from './pnpm-process.mjs';
import { runPrintingBrowserResponseAction, watchPrintingBrowserCancellation } from './application-printing-browser-lifecycle.mjs';
import { stopLoggedProcess } from '../../e2e/admin-real-stack/scripts/stop-logged-process.mjs';
import { isOutboxDrained, verifyDrainedWorkerRestart } from './worker-crash-lifecycle.mjs';
import { clickEnterpriseRequestAction } from '../../e2e/admin-real-stack/tests/support/enterprise-request-actions.mjs';

const requireE2e = createRequire(new URL('../../e2e/admin-real-stack/package.json', import.meta.url));
const requireParity = createRequire(new URL('../../e2e/admin-parity/package.json', import.meta.url));
const { chromium, expect } = requireE2e('@playwright/test');
const AxeBuilder = requireParity('@axe-core/playwright');
import { verifyEnterpriseBoundRuntime } from './application-enterprise-bound-runtime.mjs';

const requestsPath = '/api/v1/enterprise_request/enterprise-requests';

// 业务操作由生成应用的实际 Vue 完成；HTTP 只建立所属模块夹具和回读权威结果。
export async function verifyEnterpriseApprovalBrowser(appRoot, apiUrl, reportDirectory,
  { port, signal, startWorker, stopWorker, crashWorker, injectFailure, assertDeadLetter }) {
  const origin = 'http://localhost:' + port;
  const evidence = { completed: false, responses: [], fixtureResponses: [], accessibility: [], requests: [] };
  const execute = (stage, args) => {
    signal?.throwIfAborted();
    const options = { cwd: appRoot, encoding: 'utf8', timeout: 300_000 };
    const installation = stage === 'install' ? runPnpmInstall(options) : undefined;
    if (installation) {
      evidence.installAttempts = installation.attempts.length;
      installation.attempts.forEach((result, index) => writeFileSync(join(reportDirectory, 'approval-install-attempt-' + (index + 1) + '.log'),
        (result.stdout ?? '') + (result.stderr ?? '')));
    }
    const result = installation?.result ?? runPnpm(args, options);
    writeFileSync(join(reportDirectory, 'approval-' + stage + '.log'), (result.stdout ?? '') + (result.stderr ?? ''));
    assert.equal(result.status, 0, 'generated approval ' + stage + ' failed');
  };
  execute('install', ['install', '--frozen-lockfile']);
  execute('contracts', ['--filter', '@fullnet/client-contracts', 'build']);
  execute('build', ['--filter', '@fullnet/admin', 'build']);
  const stream = createWriteStream(join(reportDirectory, 'approval-vite.log'));
  const child = spawn(process.execPath, [join(appRoot, 'ui/admin/node_modules/vite/bin/vite.js'), '--host', 'localhost',
    '--port', String(port), '--strictPort', '--logLevel', 'error'], { cwd: join(appRoot, 'ui/admin'),
    env: { ...process.env, VITE_API_PROXY_TARGET: apiUrl, VITE_STRICT_CSP: '1' }, stdio: 'pipe', windowsHide: true });
  child.stdout.pipe(stream, { end: false }); child.stderr.pipe(stream, { end: false });
  let browser; let context; let cancellation; let page; let stage = 'vite'; let token; let failed = false;
  const send = async (path, method = 'GET', body, expected = 200) => {
    signal?.throwIfAborted();
    const response = await fetch(apiUrl + path, { method, headers: { Authorization: 'Bearer ' + token,
      Origin: origin, ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body), redirect: 'error',
      signal: signal ? AbortSignal.any([signal, AbortSignal.timeout(15_000)]) : AbortSignal.timeout(15_000) });
    evidence.fixtureResponses.push({ path, method, status: response.status });
    if (response.status !== expected) {
      const problem = await response.json().catch(() => null);
      // 仅保存受控诊断字段；凭据与未知服务端正文不进入报告。
      evidence.fixtureFailure = { path, method, status: response.status, expected,
        code: typeof problem?.code === 'string' && /^[a-z][a-z0-9_.-]{0,199}$/.test(problem.code) ? problem.code : null };
      assert.fail(path + ': unexpected HTTP ' + response.status);
    }
    if (expected >= 400) { await response.body?.cancel(); return; }
    return response.json();
  };
  const poll = async (read, predicate, label) => {
    const deadline = Date.now() + 90_000;
    while (true) { const value = await read(); if (predicate(value)) return value;
      assert.ok(Date.now() < deadline, label + ' timeout'); await sleep(250, undefined, { signal }); }
  };
  const action = async (path, method, click, expected = 200) => {
    const response = await runPrintingBrowserResponseAction(page,
      response => new URL(response.url()).pathname === path && response.request().method() === method, click);
    assert.equal(response.status(), expected, path + ': unexpected UI HTTP ' + response.status()); return response.json();
  };
  try {
    cancellation = watchPrintingBrowserCancellation(signal, async () => { await context?.close(); await browser?.close(); });
    const deadline = Date.now() + 60_000;
    while (true) {
      signal?.throwIfAborted(); assert.equal(child.exitCode, null, 'generated approval Vue exited');
      try { if ((await fetch(origin, { signal: AbortSignal.timeout(2_000) })).ok) break; } catch { /* 等待本次服务器。 */ }
      assert.ok(Date.now() < deadline); await sleep(500, undefined, { signal });
    }
    browser = await chromium.launch(process.platform === 'win32' ? { channel: 'msedge' } : {});
    context = await browser.newContext(); page = await context.newPage();
    page.on('response', response => {
      const path = new URL(response.url()).pathname;
      if (['/api/v1/enterprise_request/', '/api/v1/workflow/', '/api/v1/notifications/'].some(prefix => path.startsWith(prefix)))
        evidence.responses.push({ path, method: response.request().method(), status: response.status() });
    });
    await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
    const audit = async (surface, selector) => {
      await page.locator(selector).evaluate(async element => {
        await Promise.all(element.getAnimations({ subtree: true }).filter(animation => animation.effect?.getTiming().iterations !== Infinity)
          .map(animation => animation.finished.catch(() => {})));
      });
      const result = await new AxeBuilder({ page }).include(selector).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
      const violations = result.violations.map(({ id, nodes }) => ({ id, targets: nodes.map(node => node.target) }));
      evidence.accessibility.push({ surface, violations }); assert.equal(violations.length, 0, surface + ' accessibility');
    };
    stage = 'login'; await page.goto(origin);
    await page.getByLabel('账号', { exact: true }).fill('admin'); await page.getByLabel('密码', { exact: true }).fill('FullNet!2026Secure');
    await action('/api/v1/auth/login', 'POST', () => page.getByRole('button', { name: '进入控制台' }).click());
    await expect(page.getByRole('navigation', { name: '主导航' })).toBeVisible({ timeout: 30_000 });
    stage = 'tenant'; await page.goto(origin + '/#/tenant-context');
    const tenantRow = page.locator('.tenant-context-view .el-table__row').filter({ hasText: 'local' });
    await expect(tenantRow).toHaveCount(1);
    const switched = await action('/api/v1/tenancy/context', 'PUT', () => tenantRow.getByRole('button', { name: '进入租户' }).click());
    token = switched.accessToken; assert.ok(token); const tenantId = switched.context.tenantId;
    await expect(page).toHaveURL(origin + '/#/');
    stage = 'fixtures'; const me = await send('/api/v1/me');
    const unit = await send('/api/v1/organization/units', 'POST',
      { parentId: null, code: 'approval-' + randomUUID().replaceAll('-', ''), name: 'Approval acceptance unit', displayOrder: 10 }, 201);
    await send('/api/v1/organization/user-units', 'POST', { userId: me.id, unitId: unit.id, isPrimary: false }, 201);
    const target = await send('/api/v1/identity/tenant-members/provision', 'POST', { username: 'approval-' + randomUUID().slice(0, 8),
      displayName: 'Acceptance assignee', password: 'FullNet!2026Secure', memberRole: 'Member', email: null });
    assert.ok(target.userId && target.userId !== me.id);
    const candidates = await send('/api/v1/workflow/definitions/recipient-candidates?page=1&pageSize=100');
    assert.ok(candidates.items.some(item => item.id === target.userId));
    const memberPolicy = { sources: [{ resolverKindKey: 'specified_users', userIds: [target.userId] }] };
    const preview = await send('/api/v1/workflow/definitions/assignee-preview', 'POST', { assigneePolicy: memberPolicy });
    assert.ok(preview.users.some(item => item.id === target.userId)); evidence.memberCandidateAndPreview = true;
    const form = await send('/api/v1/workflow/forms', 'POST', { formKey: 'approval.' + randomUUID(), draft: {
      schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: [{ fieldKey: 'title', fieldTypeKey: 'text', required: false, constraints: {} }] }] } }, 201);
    const formVersion = await send('/api/v1/workflow/forms/' + form.id + '/publish', 'POST', { expectedRevision: form.draftRevision });
    const definitionKey = 'demo.enterprise_request.approval';
    const definition = await send('/api/v1/workflow/definitions', 'POST', { definitionKey, draft: { schemaVersion: 1, nodes: [
      { nodeKey: 'start', nodeTypeKey: 'start', nodeSchemaVersion: 1, config: { nextNodeKeys: ['approve'] } },
      { nodeKey: 'approve', nodeTypeKey: 'human.approval', nodeSchemaVersion: 1, config: { nextNodeKeys: ['end'],
        assigneePolicy: { sources: [{ resolverKindKey: 'specified_users', userIds: [me.id] }] } } },
      { nodeKey: 'end', nodeTypeKey: 'end', nodeSchemaVersion: 1, config: { nextNodeKeys: [] } }] } }, 201);
    await send('/api/v1/workflow/definitions/' + definition.id + '/publish', 'POST', { expectedRevision: definition.draftRevision, formVersionId: formVersion.id });
    const view = page.locator('.generated-crud-view');
    const create = async outcome => {
      stage = 'create-' + outcome; await page.goto(origin + '/#/enterprise-requests');
      await view.getByRole('button', { name: '创建', exact: true }).click();
      const dialog = page.getByRole('dialog', { name: '创建', exact: true });
      const number = 'EA-' + outcome + '-' + randomUUID().slice(0, 8);
      await dialog.getByLabel('所属组织 ID', { exact: true }).fill(unit.id);
      await dialog.getByLabel('申请编号', { exact: true }).fill(number);
      await dialog.getByLabel('申请标题', { exact: true }).fill('Acceptance ' + outcome);
      await dialog.getByLabel('申请总金额', { exact: true }).fill('12.50');
      await dialog.getByLabel('申请人 ID', { exact: true }).fill(me.id);
      const result = await action(requestsPath, 'POST', () => dialog.getByRole('button', { name: '保存', exact: true }).click(), 201);
      assert.equal(result.tenantId, tenantId); assert.equal(result.organizationUnitId, unit.id); assert.equal(result.status, 'Draft');
      await expect(dialog).toBeHidden(); evidence.requests.push({ id: result.id, outcome }); return result;
    };
    const approved = await create('Approved');
    const row = view.locator('.el-table__row').filter({ hasText: approved.requestNumber });
    stage = 'edit'; await clickEnterpriseRequestAction(page, row, '编辑');
    const edit = page.getByRole('dialog', { name: '编辑', exact: true }); await edit.getByLabel('申请标题', { exact: true }).fill('Acceptance Approved updated');
    await action(requestsPath + '/' + approved.id, 'PUT', () => edit.getByRole('button', { name: '保存', exact: true }).click()); await expect(edit).toBeHidden();
    stage = 'lines'; await clickEnterpriseRequestAction(page, row, '主从明细');
    const lines = page.getByRole('dialog', { name: '申请单与明细', exact: true });
    await expect(lines.getByTestId('aggregate-number')).toHaveValue(approved.requestNumber);
    await lines.getByTestId('aggregate-add-line').click();
    await lines.getByTestId('aggregate-line-description').fill('Precision item');
    await lines.getByTestId('aggregate-line-quantity').fill('1.0001');
    await lines.getByTestId('aggregate-line-price').fill('50');
    await lines.getByTestId('aggregate-line-amount').fill('50.01'); await lines.getByTestId('aggregate-total').fill('50.01');
    const savedLines = await action(requestsPath + '/' + approved.id + '/aggregate', 'PUT', () => lines.getByTestId('aggregate-save').click());
    assert.equal(savedLines.master.totalAmount, '50.01'); assert.equal(savedLines.details.length, 1);
    assert.equal(savedLines.details[0].lineAmount, '50.01'); await expect(lines).toBeHidden();
    await clickEnterpriseRequestAction(page, row, '主从明细');
    await expect(lines.getByTestId('aggregate-line-description')).toHaveValue('Precision item');
    await page.keyboard.press('Escape'); await expect(lines).toBeHidden();
    stage = 'attachments'; await clickEnterpriseRequestAction(page, row, '附件与文档');
    const attachments = page.getByRole('dialog', { name: '企业申请交付', exact: true }); const bytes = Buffer.from('owned application approval attachment');
    await attachments.locator('input[type="file"]').setInputFiles({ name: 'approval.txt', mimeType: 'text/plain', buffer: bytes });
    const uploaded = await action(requestsPath + '/' + approved.id + '/attachments', 'POST', () => attachments.getByRole('button', { name: '上传附件', exact: true }).click());
    assert.equal(uploaded.fileName, 'approval.txt');
    const attachment = attachments.locator('article').filter({ hasText: 'approval.txt' });
    await expect.poll(async () => {
      await attachments.getByRole('button', { name: '刷新状态', exact: true }).click();
      return attachment.getByRole('button', { name: '下载', exact: true }).count();
    }, { timeout: 30_000 }).toBe(1);
    const [download] = await Promise.all([page.waitForEvent('download'), attachment.getByRole('button', { name: '下载', exact: true }).click()]);
    assert.equal(download.suggestedFilename(), 'approval.txt'); assert.deepEqual(readFileSync(await download.path()), bytes);
    await audit('attachments', '.enterprise-delivery');
    await page.keyboard.press('Escape'); await expect(attachments).toBeHidden(); evidence.linesAndAttachments = true;
    const deleted = await create('Deleted');
    stage = 'detail-and-delete';
    const deletedRow = view.locator('.el-table__row').filter({ hasText: deleted.requestNumber });
    await clickEnterpriseRequestAction(page, deletedRow, '详情');
    const detail = page.getByRole('dialog', { name: '申请详情', exact: true });
    await expect(detail).toContainText(deleted.title); await detail.getByRole('button', { name: '关闭详情', exact: true }).click();
    await clickEnterpriseRequestAction(page, deletedRow, '删除');
    const deletion = page.getByRole('dialog', { name: '确认删除', exact: true });
    await deletion.getByRole('button', { name: '取消', exact: true }).click(); await expect(deletedRow).toBeVisible();
    await clickEnterpriseRequestAction(page, deletedRow, '删除');
    await action(requestsPath + '/' + deleted.id + '/delete', 'POST', () => deletion.getByTestId('enterprise-command-confirm').click());
    await expect(deletedRow).toHaveCount(0); await send(requestsPath + '/' + deleted.id, 'GET', undefined, 404);
    evidence.detailAndDelete = true;
    const rejected = await create('Rejected'); const cancelled = await create('Cancelled');
    const submit = async request => {
      stage = 'submit-' + request.id; await page.goto(origin + '/#/enterprise-requests');
      const current = view.locator('.el-table__row').filter({ hasText: request.requestNumber }); await expect(current).toBeVisible();
      await clickEnterpriseRequestAction(page, current, '提交审批');
      const dialog = page.getByRole('dialog', { name: '确认提交审批', exact: true });
      const result = await action(requestsPath + '/' + request.id + '/submit-for-approval', 'POST', () => dialog.getByRole('button', { name: '确认提交', exact: true }).click());
      assert.equal(result.status, 'Submitted'); await expect(dialog).toBeHidden(); return result;
    };
    const progress = id => send(requestsPath + '/' + id + '/approval-progress');
    for (const request of [approved, rejected, cancelled]) {
      const submitted = await submit(request); const queued = await progress(request.id);
      assert.equal(queued.deliveryState, 'queued'); assert.ok(queued.workflowInstanceId);
      const replay = await send(requestsPath + '/' + request.id + '/submit-for-approval', 'POST');
      assert.equal(replay.version, submitted.version); assert.equal((await progress(request.id)).workflowInstanceId, queued.workflowInstanceId);
    }
    evidence.queuedWithoutWorker = true; stage = 'start-worker'; await startWorker();
    const instances = new Map();
    // 首条启动已落库后直接终止进程；不假定其他消息恰好处于某个指令边界。
    const firstStarted = await poll(() => progress(approved.id), value => value.deliveryState === 'started', 'first approval start');
    stage = 'crash-after-start'; await crashWorker(); evidence.workerCrashedAfterStart = true;
    assert.equal((await progress(approved.id)).workflowInstanceId, firstStarted.workflowInstanceId);
    // 进程退出期间新提交的意图必须仍然可读，后续独立进程负责恢复。
    const crashQueued = await create('Cancelled'); await submit(crashQueued);
    assert.equal((await progress(crashQueued.id)).deliveryState, 'queued');
    stage = 'restart-after-start-crash'; await startWorker();
    for (const request of [approved, rejected, cancelled, crashQueued]) {
      const started = await poll(() => progress(request.id), value => value.deliveryState === 'started', 'approval start');
      const instance = await send('/api/v1/workflow/instances/' + started.workflowInstanceId);
      assert.equal(instance.statusKey, 'active'); assert.equal(instance.businessId, request.id); assert.ok(instance.activeTodoId);
      instances.set(request.id, instance);
    }
    stage = 'stop-worker-before-outcome'; await stopWorker(); evidence.workerStoppedBeforeOutcomes = true;
    const openInstance = async id => {
      await page.goto(origin + '/#/workflow/instances'); await page.getByTestId('workflow-instance-id').fill(id);
      await page.getByTestId('workflow-instance-search').click();
      await expect(page.getByTestId('workflow-instance-summary').getByText(id, { exact: true })).toBeVisible();
    };
    stage = 'reassign'; const initial = instances.get(approved.id); await openInstance(initial.id);
    for (const assignee of [target.userId, me.id]) {
      await page.getByTestId('workflow-instance-reassign').click();
      await page.getByTestId('workflow-reassign-user').selectOption(assignee);
      await page.getByTestId('workflow-reassign-reason').fill('Acceptance reassignment');
      await audit('reassignment', '[role="dialog"][aria-label="改派活动待办"]');
      await page.getByTestId('workflow-reassign-save').click();
      const result = await action('/api/v1/workflow/instances/' + initial.id + '/reassign', 'POST',
        () => page.locator('.el-message-box').getByRole('button', { name: '改派活动待办', exact: true }).click());
      assert.ok(result.revision > initial.revision);
      await expect(page.getByTestId('workflow-reassign-save')).toHaveCount(0);
      await expect(page.getByTestId('workflow-instance-reassign')).toBeEnabled();
    }
    evidence.reassignedAndReturned = true;
    const decide = async (request, outcome) => {
      stage = 'decision-' + outcome; await page.goto(origin + '/#/workflow/todos');
      await page.getByTestId('workflow-todo-definition-filter').fill(definitionKey); await page.getByTestId('workflow-todo-filter-apply').click();
      const businessTitle = instances.get(request.id).businessTitle; assert.ok(businessTitle);
      const todoRow = page.getByRole('row').filter({ hasText: businessTitle }); await expect(todoRow).toBeVisible({ timeout: 15_000 });
      await todoRow.getByTestId('workflow-todo-open').click(); await expect(page.getByTestId('workflow-form-renderer')).toBeVisible();
      await page.getByTestId('workflow-todo-comment').fill('Acceptance ' + outcome);
      const todoId = (await send('/api/v1/workflow/instances/' + instances.get(request.id).id)).activeTodoId;
      const result = await action('/api/v1/workflow/todos/' + todoId + '/' + outcome, 'POST', () => page.getByTestId('workflow-todo-' + outcome).click());
      assert.equal(result.statusKey, outcome === 'approve' ? 'completed' : 'rejected');
      assert.equal((await progress(request.id)).requestStatus, 'Submitted', 'business result must wait for independent Worker');
    };
    await decide(approved, 'approve'); await decide(rejected, 'reject');
    stage = 'cancel'; const cancelInstance = instances.get(cancelled.id); await openInstance(cancelInstance.id);
    await page.getByTestId('workflow-instance-cancel').click();
    const cancelResult = await action('/api/v1/workflow/instances/' + cancelInstance.id + '/cancel', 'POST',
      () => page.locator('.el-message-box').getByRole('button', { name: '取消实例', exact: true }).click());
    assert.equal(cancelResult.statusKey, 'cancelled'); assert.equal((await progress(cancelled.id)).requestStatus, 'Submitted');
    stage = 'cancel-crash-queued'; const recoveredInstance = instances.get(crashQueued.id); await openInstance(recoveredInstance.id);
    await page.getByTestId('workflow-instance-cancel').click();
    await action('/api/v1/workflow/instances/' + recoveredInstance.id + '/cancel', 'POST',
      () => page.locator('.el-message-box').getByRole('button', { name: '取消实例', exact: true }).click());
    assert.equal((await progress(crashQueued.id)).requestStatus, 'Submitted');
    stage = 'restart-worker'; await startWorker();
    const terminalRequests = [approved, rejected, cancelled, crashQueued];
    for (const request of terminalRequests) {
      const expected = evidence.requests.find(item => item.id === request.id).outcome;
      const final = await poll(() => progress(request.id), value => value.deliveryState === 'finalized', 'business outcome');
      assert.equal(final.requestStatus, expected); assert.ok(final.completedAtUtc); assert.equal(final.workflowInstanceId, instances.get(request.id).id);
      evidence.requests.find(item => item.id === request.id).finalVersion = final.requestVersion;
    }
    evidence.durableOutcomeRecovered = true;
    const inbox = () => send('/api/v1/notifications/my-inbox-messages?page=1&pageSize=100');
    const terminalTitles = new Map([[approved.id, '审批已完成'], [rejected.id, '审批已驳回'], [cancelled.id, '审批已取消'], [crashQueued.id, '审批已取消']]);
    stage = 'notification'; const messages = await poll(inbox, page => terminalRequests.every(request =>
      page.items.some(item => item.title === terminalTitles.get(request.id) && item.content?.includes(request.id))), 'business notifications');
    for (const request of terminalRequests) assert.equal(messages.items.filter(item =>
      item.title === terminalTitles.get(request.id) && item.content?.includes(request.id)).length, 1);
    stage = 'notification-progress';
    for (const request of terminalRequests) {
      const settled = await poll(() => progress(request.id), value => value.finalNotification != null
        && value.finalNotification.pendingDeliveryCount === 0, 'final notification receipt');
      assert.equal(settled.finalNotification.failedDeliveryCount, 0);
      assert.equal(settled.finalNotification.deadLetteredDeliveryCount, 0);
      assert.equal(settled.finalNotification.unknownDeliveryCount, 0);
      assert.equal(settled.finalNotification.otherDeliveryCount, 0);
      // 此夹具只发送站内信，所有者的外部渠道统计允许为零。
      assert.equal(settled.finalNotification.totalDeliveryCount, 0);
      assert.equal(settled.finalNotification.nextAttemptAtUtc, null);
      evidence.requests.find(item => item.id === request.id).finalNotification = settled.finalNotification;
    }
    await page.goto(origin + '/#/enterprise-requests');
    await view.locator('.el-table__row').filter({ hasText: approved.requestNumber }).getByRole('button', { name: '审批进度', exact: true }).click();
    const progressDialog = page.getByRole('dialog', { name: '审批进度', exact: true });
    await expect(progressDialog.getByTestId('notification-pending')).toHaveText('0');
    await expect(progressDialog.getByTestId('notification-failed')).toHaveText('0');
    await expect(progressDialog.locator('.approval-progress').first().locator('dd').first()).toHaveText('已通过');
    await audit('approval-notification-progress', '[role="dialog"][aria-label="审批进度"]');
    await page.screenshot({ path: join(reportDirectory, 'approval-notification-progress.png'), fullPage: true });
    const progressCancel = progressDialog.getByRole('button', { name: '取消', exact: true });
    await progressCancel.scrollIntoViewIfNeeded(); await progressCancel.focus(); await page.keyboard.press('Tab');
    await expect.poll(() => progressDialog.evaluate(element => element.contains(document.activeElement))).toBe(true);
    await page.keyboard.press('Escape'); await expect(progressDialog).toBeHidden();
    evidence.notificationProgressViewed = true; evidence.approvalProgressStatusLocalized = true; evidence.approvalProgressKeyboardClose = true;
    const message = messages.items.find(item => item.title === terminalTitles.get(approved.id) && item.content?.includes(approved.id)); assert.ok(message);
    await page.goto(origin + '/#/notifications/inbox-messages');
    const messageRow = page.locator('.inbox-messages-data-table .el-table__row').filter({ hasText: message.content });
    await expect(messageRow).toHaveCount(1); await messageRow.click();
    await expect(page.getByTestId('inbox-messages-detail-drawer')).toContainText(approved.id); evidence.notificationViewed = true;
    await page.screenshot({ path: join(reportDirectory, 'approval-inbox.png'), fullPage: true });
    const drainAndRestoreTenant = async phase => {
      stage = 'drain-' + phase + '-restart';
      // 保持正式单会话策略，通过实际页面切回 Host 再返回租户；每次只使用重新签发的令牌。
      await page.goto(origin + '/#/tenant-context');
      const hostContext = await action('/api/v1/tenancy/context', 'PUT', () => page.getByTestId('return-host').click());
      token = hostContext.accessToken; assert.ok(token); assert.equal(hostContext.context.tenantId, null);
      await expect(page.getByTestId('return-host')).toHaveCount(0);
      // 只读查询所有者积压；活动租约或未到期重试不能提前通过。
      const drained = await poll(() => send('/api/v1/messaging/delivery-status/'),
        value => isOutboxDrained(value.backlog), 'Outbox recovery drain');
      evidence[phase === 'before' ? 'outboxDrainedBeforeCrash' : 'outboxDrainedAfterCrash'] = drained.backlog;
      const returned = await action('/api/v1/tenancy/context', 'PUT', () => page.locator('.tenant-context-view .el-table__row')
        .filter({ hasText: 'local' }).getByRole('button', { name: '进入租户' }).click());
      token = returned.accessToken; assert.ok(token); assert.equal(returned.context.tenantId, tenantId);
      await expect(page).toHaveURL(origin + '/#/'); evidence.restoredTenantAfterDrain = true;
      return drained.backlog;
    };
    const restartProof = await verifyDrainedWorkerRestart({ drain: drainAndRestoreTenant, readInbox: inbox,
      // 两次排空都核对终态唯一性，防止排空期间的重复投递被纳入稳定基线。
      validateInbox: snapshot => {
        for (const request of terminalRequests) assert.equal(snapshot.items.filter(item =>
          item.title === terminalTitles.get(request.id) && item.content?.includes(request.id)).length, 1,
        'terminal notification must be unique');
      },
      restart: async () => { stage = 'restart-idempotency'; await crashWorker(); await startWorker(); } });
    evidence.inboxMessageIdsBeforeRestart = restartProof.messageIds;
    stage = 'restart-idempotency';
    for (const request of terminalRequests) {
      const final = await progress(request.id); assert.equal(final.requestVersion, evidence.requests.find(item => item.id === request.id).finalVersion);
      assert.equal(final.workflowInstanceId, instances.get(request.id).id);
      const receipt = evidence.requests.find(item => item.id === request.id).finalNotification;
      assert.equal(final.finalNotification.intentId, receipt.intentId);
      assert.equal(final.finalNotification.totalDeliveryCount, receipt.totalDeliveryCount);
    }
    const list = await send('/api/v1/workflow/instances?page=1&pageSize=100&definitionKey=' + definitionKey);
    for (const request of terminalRequests) assert.equal(list.items.filter(item => item.businessId === request.id).length, 1);
    evidence.restartStable = true;
    stage = 'bound-runtime';
    evidence.boundRuntime = { completed: false };
    await verifyEnterpriseBoundRuntime({ create, submit, send, poll, stopWorker, startWorker,
      evidence: evidence.boundRuntime, onStage: step => { stage = 'bound-runtime-' + step; },
      injectFailure: ids => injectFailure({ ...ids, tenantId }), assertDeadLetter: ids => assertDeadLetter({ ...ids, tenantId }), drain: drainAndRestoreTenant });
    evidence.completed = true; return evidence;
  } catch (error) {
    failed = true; evidence.failureKind = error?.name ?? 'Error';
    evidence.controlledFailure = { code: typeof error?.code === 'string' && /^[A-Za-z0-9_.-]{1,100}$/u.test(error.code) ? error.code : null,
      commandExitCode: Number.isInteger(error?.commandExitCode) ? error.commandExitCode : null }; evidence.error = stage + ': generated approval browser acceptance failed';
    // 凭据与未知服务端正文不进入证据；固定阶段足以定位相应拥有的日志。
    throw new Error(evidence.error);
  } finally {
    const errors = [];
    try { await cancellation?.dispose(); } catch (error) { errors.push(error); }
    if (failed && page) try { await page.screenshot({ path: join(reportDirectory, 'approval-failure.png'), fullPage: true }); } catch { /* 页面可能已取消。 */ }
    try { await context?.close(); } catch (error) { errors.push(error); }
    try { await browser?.close(); } catch (error) { errors.push(error); }
    try { await stopLoggedProcess(child, stream); } catch (error) { errors.push(error); }
    evidence.cleanupSucceeded = errors.length === 0; writeFileSync(join(reportDirectory, 'approval-browser.json'), JSON.stringify(evidence, null, 2));
    if (errors.length && !failed) throw new AggregateError(errors, 'Approval browser cleanup failed');
  }
}
