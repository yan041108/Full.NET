import { expect, test } from '@playwright/test';
import { clickMainNavLink, enterDevelopmentTenant, loginAsHostAdmin } from './support/real-stack-auth.mjs';
import { clickEnterpriseRequestAction } from './support/enterprise-request-actions.mjs';

const requestPath = '/api/v1/enterprise_request/enterprise-requests';
const unitId = process.env.FULLNET_E2E_ENTERPRISE_UNIT_ID;
const actorId = process.env.FULLNET_E2E_ENTERPRISE_ACTOR_ID;

test.beforeEach(async ({ page }) => {
  test.setTimeout(90_000);
  if (!unitId || !actorId) {
    throw new Error('企业申请是应用样板，请通过 EnterpriseRequestFoundationBrowserUiTests.Real_browser_application_crud_with_sql_server 运行。');
  }
  page.setDefaultTimeout(15_000);
  await loginAsHostAdmin(page);
});

async function openList(page) {
  const listResponse = page.waitForResponse(response => new URL(response.url()).pathname === requestPath
    && response.request().method() === 'GET');
  await clickMainNavLink(page, /企业申请/);
  expect((await listResponse).status()).toBe(200);
}

test('租户管理员通过 Vue 创建、编辑和删除企业申请单', async ({ page }) => {
  await enterDevelopmentTenant(page, 'Acme Corporation');
  await openList(page);
  const view = page.locator('.generated-crud-view');
  await view.getByRole('button', { name: '创建', exact: true }).click();
  const createDialog = page.getByRole('dialog', { name: '创建', exact: true });
  const requestNumber = `REQ-${Date.now()}`;
  const title = `E2E request ${requestNumber}`;
  await createDialog.getByLabel('所属组织 ID', { exact: true }).fill(unitId);
  await createDialog.getByLabel('申请编号', { exact: true }).fill(requestNumber);
  await createDialog.getByLabel('申请标题', { exact: true }).fill(title);
  await createDialog.getByLabel('申请总金额', { exact: true }).fill('12.5');
  await createDialog.getByLabel('申请人 ID', { exact: true }).fill(actorId);
  const createdResponse = page.waitForResponse(response => new URL(response.url()).pathname === requestPath
    && response.request().method() === 'POST');
  await createDialog.getByRole('button', { name: '保存', exact: true }).click();
  const createdHttp = await createdResponse;
  expect(createdHttp.status()).toBe(201);
  const created = await createdHttp.json();
  expect(created.organizationUnitId).toBe(unitId);
  expect(created.createdById).toBe(actorId);
  await expect(createDialog).toBeHidden();
  const row = view.locator('.el-table__row').filter({ hasText: requestNumber });
  await expect(row).toContainText(title);

  const detailResponse = page.waitForResponse(response => new URL(response.url()).pathname === `${requestPath}/${created.id}`
    && response.request().method() === 'GET');
  await clickEnterpriseRequestAction(page, row, '详情');
  expect((await detailResponse).status()).toBe(200);
  const detailDialog = page.getByRole('dialog', { name: '申请详情', exact: true });
  await expect(detailDialog).toContainText(title);
  await expect(detailDialog).toContainText('草稿');
  await detailDialog.getByRole('button', { name: '关闭详情', exact: true }).click();
  await expect(detailDialog).toBeHidden();

  await clickEnterpriseRequestAction(page, row, '编辑');
  const editDialog = page.getByRole('dialog', { name: '编辑', exact: true });
  await editDialog.getByLabel('申请标题', { exact: true }).fill(`${title} updated`);
  const updatedResponse = page.waitForResponse(response => new URL(response.url()).pathname === `${requestPath}/${created.id}`
    && response.request().method() === 'PUT');
  await editDialog.getByRole('button', { name: '保存', exact: true }).click();
  expect((await updatedResponse).status()).toBe(200);
  await expect(editDialog).toBeHidden();
  await expect(row).toContainText(`${title} updated`);

  const aggregatePath = `${requestPath}/${created.id}/aggregate`;
  const linesDialog = page.getByRole('dialog', { name: '申请单与明细', exact: true });
  async function openLines() {
    const response = page.waitForResponse(r => new URL(r.url()).pathname === aggregatePath && r.request().method() === 'GET');
    await clickEnterpriseRequestAction(page, row, '主从明细');
    expect((await response).status()).toBe(200);
    await expect(linesDialog.getByTestId('aggregate-number')).toHaveValue(requestNumber);
  }
  await openLines();
  await linesDialog.getByTestId('aggregate-add-line').click();
  await linesDialog.getByTestId('aggregate-line-description').fill('E2E precision item');
  await linesDialog.getByTestId('aggregate-line-quantity').fill('1.0001');
  await linesDialog.getByTestId('aggregate-line-price').fill('50');
  await linesDialog.getByTestId('aggregate-line-amount').fill('50.01');
  await linesDialog.getByTestId('aggregate-total').fill('50.01');
  const savedLines = page.waitForResponse(r => new URL(r.url()).pathname === aggregatePath && r.request().method() === 'PUT');
  await linesDialog.getByTestId('aggregate-save').click();
  const savedLinesHttp = await savedLines;
  expect(savedLinesHttp.status(), await savedLinesHttp.text()).toBe(200);
  const savedLinesBody = await savedLinesHttp.json();
  expect(savedLinesBody.master.totalAmount).toBe('50.01');
  expect(savedLinesBody.details).toHaveLength(1);
  expect(savedLinesBody.details[0].lineAmount).toBe('50.01');
  await expect(linesDialog).toBeHidden();
  await expect(row).toContainText('50.01');
  await openLines();
  await expect(linesDialog.getByTestId('aggregate-line-description')).toHaveValue('E2E precision item');
  await expect(linesDialog.getByTestId('aggregate-line-quantity')).toHaveValue('1.0001');
  await expect(linesDialog.getByTestId('aggregate-line-amount')).toHaveValue('50.01');
  await page.keyboard.press('Escape');
  await expect(linesDialog).toBeHidden();

  const deletePath = `${requestPath}/${created.id}/delete`;
  const deletes = [];
  page.on('request', request => {
    if (new URL(request.url()).pathname === deletePath && request.method() === 'POST') deletes.push(request);
  });
  await clickEnterpriseRequestAction(page, row, '删除');
  const deleteDialog = page.getByRole('dialog', { name: '确认删除', exact: true });
  await expect(deleteDialog).toContainText(requestNumber);
  await deleteDialog.getByRole('button', { name: '取消', exact: true }).click();
  await expect(deleteDialog).toBeHidden();
  await expect(row).toBeVisible();
  expect(deletes).toHaveLength(0);
  await clickEnterpriseRequestAction(page, row, '删除');
  const deletedResponse = page.waitForResponse(r => new URL(r.url()).pathname === deletePath && r.request().method() === 'POST');
  await deleteDialog.getByTestId('enterprise-command-confirm').click();
  expect((await deletedResponse).status()).toBe(200);
  await expect(row).toHaveCount(0);
  expect(deletes).toHaveLength(1);
  await expect(view.getByRole('alert')).toHaveCount(0);
});

test('Host 管理员未进入租户时不显示企业申请，直接访问返回无权限页', async ({ page }) => {
  const navigation = page.getByRole('navigation', { name: '主导航' });
  await expect(navigation.getByRole('link', { name: /租户上下文/ })).toBeVisible();
  await expect(navigation.getByRole('link', { name: /企业申请/ })).toHaveCount(0);
  await page.goto('/#/enterprise-requests');
  await expect(page).toHaveURL(/#\/403$/);
  await expect(page.getByRole('heading', { name: '没有访问权限' })).toBeVisible();
  await expect(page.locator('.generated-crud-view')).toHaveCount(0);
});
