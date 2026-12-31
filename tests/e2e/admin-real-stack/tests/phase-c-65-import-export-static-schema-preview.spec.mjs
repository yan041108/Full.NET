import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  enterDevelopmentTenant,
  loginAsHostAdmin
} from './support/real-stack-auth.mjs';
import {
  createImportExportTaskViaApi,
  downloadImportExportTemplateViaApi,
  expectOrganizationPositionsSchema,
  listImportExportSchemasViaApi,
  organizationPositionsWorksheetKey,
  organizationTenantPositionsSchemaKey
} from './support/import-export-real-stack.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function requireVue(clientKind) {
  test.skip(clientKind === 'layui', 'ImportExport 任务页仅 Vue 交付线');
}

test('API：静态 Schema 模板下载与预校验入队（清单 65，职位消费者）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);

  const { response: schemasResponse, accessToken } = await listImportExportSchemasViaApi(
    request,
    clientKind
  );
  expect(schemasResponse.ok()).toBeTruthy();
  const schemas = await schemasResponse.json();
  expectOrganizationPositionsSchema(schemas);

  const templateResponse = await downloadImportExportTemplateViaApi(
    request,
    clientKind,
    organizationTenantPositionsSchemaKey,
    organizationPositionsWorksheetKey,
    accessToken
  );
  expect(templateResponse.ok()).toBeTruthy();
  const templateBytes = await templateResponse.body();

  const createResponse = await createImportExportTaskViaApi(
    request,
    clientKind,
    organizationTenantPositionsSchemaKey,
    organizationPositionsWorksheetKey,
    templateBytes,
    'tenant-positions-import.xlsx',
    accessToken
  );
  expect(createResponse.status()).toBe(201);
  const task = await createResponse.json();
  expect(task.schemaKey).toBe(organizationTenantPositionsSchemaKey);
  expect(task.worksheetKey).toBe(organizationPositionsWorksheetKey);
  expect(['preview_succeeded', 'preview_failed']).toContain(task.statusKey);

  const listResponse = await request.get(
    `${apiBaseUrl}/api/v1/import-export/tasks?page=1&pageSize=10&schemaKey=${encodeURIComponent(organizationTenantPositionsSchemaKey)}`,
    {
      headers: {
        Authorization: `Bearer ${accessToken}`,
        Origin: adminOrigin(clientKind)
      }
    }
  );
  expect(listResponse.ok()).toBeTruthy();
  const pageResult = await listResponse.json();
  expect(pageResult.items.some((entry) => entry.id === task.id)).toBe(true);
});

test('UI：导入任务页下载真实模板并上传预校验（清单 65）', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);
  test.setTimeout(90_000);

  await loginAsHostAdmin(page);
  await enterDevelopmentTenant(page);
  await clickMainNavLink(page, /导入任务/);

  await expect(page.getByRole('heading', { name: '导入任务', exact: true })).toBeVisible({
    timeout: 20_000
  });
  await expect(page.getByTestId('import-export-task-create')).toBeVisible();
  await page.getByTestId('import-export-task-create').click();
  const dialog = page.getByRole('dialog', { name: '提交导入', exact: true });
  await dialog.getByTestId('import-create-schema').click();
  await page.getByRole('option', { name: '租户职位', exact: true }).click();
  await dialog.getByTestId('import-create-worksheet').click();
  await page.getByRole('option', { name: '职位', exact: true }).click();
  const downloading = page.waitForEvent('download');
  await dialog.getByTestId('import-create-template').click();
  const download = await downloading;
  const chunks = [];
  for await (const chunk of await download.createReadStream()) chunks.push(chunk);
  const bytes = Buffer.concat(chunks);
  expect(bytes.subarray(0, 2).toString()).toBe('PK');
  await dialog.getByTestId('import-create-file').setInputFiles({ name: 'template.xlsx',
    mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: bytes });
  await dialog.getByTestId('import-create-submit').click();
  await expect(page.getByRole('dialog', { name: '任务详情', exact: true })).toBeVisible();
  await expect(dialog).not.toBeVisible();
  await expect(page.getByText('403', { exact: true })).toHaveCount(0);
});
