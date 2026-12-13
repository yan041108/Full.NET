import { expect, test } from '@playwright/test';
import { setMockSessionCookie } from '../support/authenticated-session.mjs';

const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf290';
const definitionId = '019bc2b1-2a40-7cc3-8992-a80de51bf291';
const versionId = '019bc2b1-2a40-7cc3-8992-a80de51bf292';
const formVersionId = '019bc2b1-2a40-7cc3-8992-a80de51bf293';
const userId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';
const candidates = [
  { id: '019bc2b1-2a40-7cc3-8992-a80de51bf295', username: 'reviewer.one', displayName: '审核员甲' },
  { id: '019bc2b1-2a40-7cc3-8992-a80de51bf296', username: 'reviewer.two', displayName: '审核员乙' }
];
const at = '2026-12-12T10:00:00Z';
const draft = { schemaVersion: 1, nodes: [
  { nodeKey: 'start', nodeTypeKey: 'start', nodeSchemaVersion: 1, config: { nextNodeKeys: ['review'] } },
  { nodeKey: 'review', nodeTypeKey: 'human.approval', nodeSchemaVersion: 1, config: { nodeName: '审核', nextNodeKeys: ['end'] } },
  { nodeKey: 'end', nodeTypeKey: 'end', nodeSchemaVersion: 1, config: { nextNodeKeys: [] } }
] };
const schema = { schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: [
  { fieldKey: 'reason', fieldTypeKey: 'text', required: true, constraints: {} }
] }] };
const definition = { id: definitionId, definitionKey: 'purchase.approval', statusKey: 'active', version: 2,
  draft, draftRevision: 2, businessTitleTemplate: null, latestPublishedVersionId: versionId, createdAtUtc: at, updatedAtUtc: at };
const metadata = { versionNumber: 1, schemaVersion: 1, contentHash: 'a'.repeat(64), publishedById: userId, publishedAtUtc: at };
const selectionPath = `/workflow/definition-versions/${versionId}/starter-selections`;
const application = { definitionVersionId: versionId, businessType: 'purchase', businessId: 'PO-101', initialValues: { reason: '采购申请' } };

// 在 HTTP 边界核对普通租户成员的实际请求，不操作页面内部状态或连接真实服务。
async function setup(page, { formsRead = true, createForm = false } = {}) {
  const writes = [], privateReads = [], errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const permissions = ['workflow.definitions.read', 'workflow.instances.start'];
  if (formsRead) permissions.push('workflow.forms.read');
  if (createForm) permissions.push('workflow.forms.create');
  await setMockSessionCookie(page.context());
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.slice('/api/v1'.length);
    const json = (body, status = 200) => route.fulfill({ json: body, status });
    if (path === '/auth/refresh') return json({ accessToken: 'fixture-access', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' });
    if (path === '/me') return json({ id: userId, username: 'member', displayName: '申请人', tenantId,
      scope: 'tenant:' + tenantId.replaceAll('-', ''), actorScope: 'tenant', isSuperAdministrator: false,
      passwordChangeRequired: false, permissions, sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297',
      preferredLocale: 'zh-CN', profileVersion: 1 });
    if (createForm && path === '/navigation') return json([{ id: 'workflow-forms', parentId: null, routeName: 'workflow-forms',
      path: '/workflow/forms', componentKey: 'workflow-forms', title: '工作流表单', caption: '', icon: 'document',
      order: 1, requiredPermission: 'workflow.forms.read', children: [] }]);
    if (createForm && path === '/workflow/forms') {
      if (request.method() === 'GET') return json([]);
      const body = request.postDataJSON();
      writes.push(body);
      return json({ id: '019bc2b1-2a40-7cc3-8992-a80de51bf298', formKey: 'other.form', statusKey: 'active',
        draftRevision: 1, version: 1, latestPublishedVersionId: null, createdAtUtc: at, updatedAtUtc: null, draft: body.draft }, 201);
    }
    if (path === '/navigation') return json([{ id: 'workflow-definitions', parentId: null, routeName: 'workflow-definitions',
      path: '/workflow/definitions', componentKey: 'workflow-definitions', title: '工作流定义', caption: '', icon: 'document',
      order: 1, requiredPermission: 'workflow.definitions.read', children: [] }]);
    if (path === '/workflow/definitions') return json([definition]);
    if (path === `/workflow/definitions/${definitionId}`) return json(definition);
    if (path === `/workflow/definitions/${definitionId}/versions`) return json([{
      ...metadata, id: versionId, definitionId, formVersionId, businessTitleTemplate: null, canonicalJson: JSON.stringify(draft)
    }]);
    if (path.startsWith(selectionPath) || path.startsWith('/workflow/form-versions/')) privateReads.push(path);
    if (path === `/workflow/form-versions/${formVersionId}`) return json({
      ...metadata, id: formVersionId, formDefinitionId: '019bc2b1-2a40-7cc3-8992-a80de51bf298',
      adapterVersion: 1, componentCatalogVersion: 1, formSchemaJson: JSON.stringify(schema), webRenderSchemaJson: JSON.stringify(schema)
    });
    if (path === selectionPath) return json({ definitionVersionId: versionId, items: [
      { selectionKey: 'reviewChoice', nodeKey: 'review', nodeName: '审核人', modeKey: 'single', maximumUsers: 1, rangeKey: 'role_members' }
    ] });
    if (path === selectionPath + '/reviewChoice/candidates') return json({ items: candidates, total: 2, page: 1, pageSize: 20 });
    if (path === '/workflow/instances' && request.method() === 'POST') {
      const body = request.postDataJSON();
      writes.push(body);
      // 首次返回其他业务单的回执，页面不能将其认作当前申请已成功。
      return json({ id: '019bc2b1-2a40-7cc3-8992-a80de51bf299', definitionVersionId: versionId, formVersionId,
        businessType: body.businessType, businessId: writes.length === 1 ? 'PO-other' : body.businessId,
        businessTitle: null, statusKey: 'active', revision: 1, activeTodoId: null, startedAtUtc: at }, 201);
    }
    return route.fulfill({ status: 404 });
  });
  if (createForm) {
    await page.goto('/#/workflow/forms');
    return { writes, privateReads, errors };
  }
  await page.goto('/#/workflow/definitions');
  await page.getByTestId('workflow-definition-versions').click();
  await expect(page.getByTestId('workflow-definition-reload-versions')).toBeEnabled();
  await expect(page.locator('.workflow-definitions__versions li')).toHaveCount(1);
  return { writes, privateReads, errors };
}

async function fillApplication(page) {
  await page.getByTestId('workflow-definition-start').click();
  const drawer = page.getByRole('dialog', { name: '发起工作流实例' });
  await expect(drawer.getByTestId('workflow-business-id')).toHaveValue('');
  await drawer.getByTestId('workflow-business-type').fill(application.businessType);
  await drawer.getByTestId('workflow-business-id').fill(application.businessId);
  await drawer.locator('[data-field-key="reason"] input').fill(application.initialValues.reason);
  await expect(drawer.getByTestId('workflow-start-submit')).toBeDisabled();
  const first = drawer.getByTestId('workflow-starter-candidate-' + candidates[0].id);
  await first.focus();
  await expect(first).toBeFocused();
  await first.press('Enter');
  return drawer;
}

async function expectInsideViewport(locator, width) {
  await expect(locator).toBeVisible();
  await expect.poll(async () => {
    const box = await locator.boundingBox();
    return box !== null && box.x >= 0 && box.x + box.width <= width + 1;
  }).toBe(true);
}

async function expectRecoveryLayout(dialog, width) {
  await expectInsideViewport(dialog, width);
  const footer = dialog.locator('.el-dialog__footer');
  await expect.poll(() => footer.evaluate(element => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(1);
}

for (const { width, changeReviewer } of [{ width: 1280, changeReviewer: false }, { width: 390, changeReviewer: true }, { width: 320, changeReviewer: false }]) {
  test(`普通成员发起回执不符，关闭重开后${changeReviewer ? '换人使用新键' : '同一申请复用原键'}（${width}px）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const { writes, errors } = await setup(page);
    const first = await fillApplication(page);
    await first.getByTestId('workflow-start-submit').click();
    await expect(first.getByTestId('workflow-start-recover')).toBeVisible();
    await expect(first.getByTestId('workflow-start-submit')).toBeDisabled();
    await expect(first.locator('[data-field-key="reason"] input')).toHaveValue(application.initialValues.reason);
    expect(writes).toEqual([{ ...application, assigneeSelections: { reviewChoice: [candidates[0].id] }, idempotencyKey: expect.any(String) }]);
    await first.locator('.workflow-definitions__decision-bar').getByRole('button', { name: '关闭' }).click();
    await expect(first).toBeHidden();
    const drawer = await fillApplication(page);
    const submit = drawer.getByTestId('workflow-start-submit');
    const recover = drawer.getByTestId('workflow-start-recover');
    if (changeReviewer) await drawer.getByTestId('workflow-starter-candidate-' + candidates[1].id).click();
    await expect(submit).toBeDisabled();
    await expectInsideViewport(recover, width);
    const drawerBody = drawer.locator('.el-drawer__body');
    await expect.poll(() => drawerBody.evaluate(element => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(1);
    await recover.click();
    const dialog = page.getByRole('dialog', { name: '确认未知操作的重试风险' });
    await expect(dialog).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await expect(submit).toBeDisabled();
    await recover.click();
    const confirm = dialog.getByTestId('workflow-recovery-confirm');
    await expectInsideViewport(confirm, width);
    await expectRecoveryLayout(dialog, width);
    await confirm.click();
    await expect(dialog).toBeHidden();
    await expect(submit).toBeEnabled();
    expect(writes).toHaveLength(1);
    await expectInsideViewport(submit, width);
    await submit.click();
    await expect(drawer).toBeHidden();
    await expect(page.getByTestId('workflow-definition-receipt')).toContainText('已确认完成');
    expect(writes).toHaveLength(2);
    if (changeReviewer) {
      expect(writes[1].idempotencyKey).not.toBe(writes[0].idempotencyKey);
      expect(writes[1]).toEqual({ ...application, assigneeSelections: { reviewChoice: [candidates[1].id] }, idempotencyKey: expect.any(String) });
    } else expect(writes[1]).toEqual(writes[0]);
    expect(errors).toEqual([]);
  });
}

test('320px 表单创建回执不符时确认按钮留在弹窗内，确认不会自动再次创建', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 844 });
  const { writes, errors } = await setup(page, { createForm: true });
  await page.getByTestId('workflow-form-create').click();
  await page.getByTestId('workflow-form-key').fill('purchase.form');
  const submit = page.getByTestId('workflow-form-create-submit');
  await submit.click();
  await page.locator('aside.workflow-forms__panel').getByRole('button', { name: '确认后允许再次操作' }).click();
  const dialog = page.getByRole('dialog', { name: '确认未知操作的重试风险' });
  await expectRecoveryLayout(dialog, 320);
  await expect(submit).toBeDisabled();
  await dialog.getByRole('button', { name: '确认后允许再次操作' }).click();
  await expect(dialog).toBeHidden();
  await expect(submit).toBeEnabled();
  expect(writes).toHaveLength(1);
  expect(errors).toEqual([]);
});

test('缺少表单读取权限时不展示发起入口，也不请求表单和候选人', async ({ page }) => {
  const { writes, privateReads, errors } = await setup(page, { formsRead: false });
  await expect(page.getByTestId('workflow-definition-start')).toHaveCount(0);
  expect(privateReads).toEqual([]);
  expect(writes).toEqual([]);
  expect(errors).toEqual([]);
});
