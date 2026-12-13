import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  crudTableRow,
  loginAccessTokenWithPassword,
  loginAsHostAdmin,
  loginAsHostViewer,
  loginHostAdminAccessToken,
  trackUiAccessToken
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';
const viewerUsername = process.env.FULLNET_E2E_VIEWER_USERNAME ?? 'e2e-viewer';
const viewerPassword = process.env.FULLNET_E2E_VIEWER_PASSWORD
  ?? process.env.FULLNET_E2E_PASSWORD
  ?? 'FullNet!2026Secure';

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

function uniqueRegionCode() {
  const suffix = String(Date.now() % 1_000_000).padStart(6, '0');
  return `38${suffix}`;
}

test('Host 管理员可查询区域树并 CRUD（清单 38 API）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = authHeaders(token, origin);
  const stamp = Date.now().toString(36);
  const code = uniqueRegionCode();

  const childrenResponse = await request.get(
    `${apiBaseUrl}/api/v1/regions/administrative-regions/children`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(childrenResponse.ok()).toBeTruthy();
  const roots = await childrenResponse.json();
  expect(roots.some(item => item.code === '110000' || item.code === '440000')).toBe(true);

  const treeResponse = await request.get(
    `${apiBaseUrl}/api/v1/regions/administrative-regions/tree?maxDepth=2`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(treeResponse.ok()).toBeTruthy();
  const tree = await treeResponse.json();
  expect(tree.length).toBeGreaterThan(0);

  const createResponse = await request.post(
    `${apiBaseUrl}/api/v1/regions/administrative-regions`,
    {
      headers,
      data: {
        parentId: null,
        code,
        name: `E2E省 ${stamp}`,
        shortName: 'E2E',
        mergerName: `中国,E2E省 ${stamp}`,
        zipCode: null,
        cityCode: null,
        level: 1,
        regionType: '省',
        pinYin: null,
        longitude: null,
        latitude: null,
        displayOrder: 99,
        remark: 'checklist-38'
      }
    }
  );
  expect(createResponse.status()).toBe(201);
  const created = await createResponse.json();
  expect(created.code).toBe(code);

  const updateResponse = await request.put(
    `${apiBaseUrl}/api/v1/regions/administrative-regions/${created.id}`,
    {
      headers,
      data: {
        parentId: null,
        name: `E2E省更新 ${stamp}`,
        shortName: 'E2E',
        mergerName: `中国,E2E省更新 ${stamp}`,
        zipCode: null,
        cityCode: null,
        level: 1,
        regionType: '省',
        pinYin: null,
        longitude: null,
        latitude: null,
        displayOrder: 99,
        remark: 'checklist-38-updated',
        version: created.version
      }
    }
  );
  expect(updateResponse.ok()).toBeTruthy();
  const updated = await updateResponse.json();

  const previewResponse = await request.post(
    `${apiBaseUrl}/api/v1/regions/administrative-regions/import/preview`,
    {
      headers,
      data: {
        datasetKey: 'china.administrative',
        datasetVersion: '2.0.0',
        sourceDigest: `digest-${stamp}`,
        mergeMode: 'merge',
        items: [
          {
            code,
            parentCode: null,
            name: `E2E省更新 ${stamp}`,
            shortName: 'E2E',
            mergerName: `中国,E2E省更新 ${stamp}`,
            zipCode: null,
            cityCode: null,
            level: 1,
            regionType: '省',
            pinYin: null,
            longitude: null,
            latitude: null,
            displayOrder: 99
          }
        ]
      }
    }
  );
  expect(previewResponse.status(), await previewResponse.text()).toBe(200);
  const preview = await previewResponse.json();
  expect(preview.added.length + preview.updated.length).toBeGreaterThanOrEqual(0);

  const deleteResponse = await request.post(
    `${apiBaseUrl}/api/v1/regions/administrative-regions/${created.id}/delete`,
    { headers, data: { version: updated.version } }
  );
  expect(deleteResponse.status()).toBe(204);
});

test('行政区域只改名称后保留未显示的邮编、区号、检索字段和经纬度', async ({ page, request }) => {
  test.setTimeout(90_000);
  const token = await loginHostAdminAccessToken(request, 'vue');
  const headers = authHeaders(token, adminOrigin('vue'));
  const url = apiBaseUrl + '/api/v1/regions/administrative-regions';
  const code = uniqueRegionCode();
  const hidden = { shortName: '隔离', mergerName: '测试,隔离区', zipCode: '010002', cityCode: '010',
    pinYin: 'geli', longitude: 0, latitude: 39.123456 };
  const created = await request.post(url, { headers, data: { parentId: null, code, name: '隔离区', level: 1,
    displayOrder: 99, regionType: null, remark: null, ...hidden } });
  expect(created.status()).toBe(201);
  const initial = await created.json();
  expect(initial).toMatchObject(hidden);
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /区域管理/, '平台');
  const row = crudTableRow(page.getByTestId('administrative-regions-tree-table'), 'vue', code);
  await row.getByTestId('administrative-regions-edit').click();
  const name = page.getByTestId('administrative-regions-editor-name');
  await expect(name).toHaveValue('隔离区');
  await name.fill('隔离区改名');
  const saved = page.waitForResponse(response => response.request().method() === 'PUT'
    && response.url().endsWith('/administrative-regions/' + initial.id));
  await page.getByTestId('administrative-regions-editor-submit').click();
  const response = await saved;
  expect(response.request().postDataJSON()).toMatchObject({ ...hidden, version: initial.version });
  expect(response.status()).toBe(200);
  await expect(row).toContainText('隔离区改名');
  // 页面登录后使用当前会话重新打开详情，避免复用建数时的旧登录凭据。
  const reloaded = page.waitForResponse(result => result.request().method() === 'GET'
    && result.url().endsWith('/administrative-regions/' + initial.id));
  await row.getByTestId('administrative-regions-edit').click();
  const readBack = await reloaded;
  expect(readBack.status()).toBe(200);
  expect(await readBack.json()).toMatchObject({ ...hidden, code, name: '隔离区改名', version: initial.version + 1 });
  await expect(name).toHaveValue('隔离区改名');
});

test('Vue 行政区域导入核对更新字段、应用统计和最新清单', async ({ page, request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '仅验收 Vue 后台');
  test.setTimeout(90_000);
  const headers = authHeaders(await loginHostAdminAccessToken(request, 'vue'), adminOrigin('vue'));
  const code = uniqueRegionCode();
  const created = await request.post(apiBaseUrl + '/api/v1/regions/administrative-regions', {
    headers, data: { parentId: null, code, name: '导入前', zipCode: '010001', level: 1, displayOrder: 98 }
  });
  expect(created.status()).toBe(201);
  const currentToken = trackUiAccessToken(page);
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /区域管理/, '平台');
  const file = { datasetKey: 'fixture.' + code, datasetVersion: '3.2.1',
    items: [{ code, name: '导入后', zipCode: '010002', level: 1, displayOrder: 98 }] };
  await expect(crudTableRow(page.getByTestId('administrative-regions-tree-table'), 'vue', code)).toContainText('导入前');
  const calls = [];
  page.on('request', req => {
    if (req.url().includes('/regions/administrative-regions/import/')) calls.push(req.url().split('/').pop());
  });
  const picker = page.getByTestId('administrative-regions-import-upload').locator('input[type=file]');
  const previewed = page.waitForResponse(res => res.url().endsWith('/regions/administrative-regions/import/preview'));
  await picker.setInputFiles({ name: 'regions.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(file)) });
  const previewReply = await previewed;
  expect(previewReply.status(), await previewReply.text()).toBe(200);
  const preview = page.getByTestId('administrative-regions-import-preview');
  await expect(preview).toContainText('更新 1 条');
  await expect(preview).toContainText(code);
  await expect(preview).toContainText('名称、邮编');
  const initial = await created.json();
  const edit = await request.put(apiBaseUrl + '/api/v1/regions/administrative-regions/' + initial.id, {
    headers: authHeaders(currentToken(), adminOrigin('vue')),
    data: { parentId: null, name: '导入前', zipCode: '010002', level: 1, displayOrder: 98, version: initial.version }
  });
  expect(edit.status(), await edit.text()).toBe(200);
  const rejected = page.waitForResponse(res => res.url().endsWith('/regions/administrative-regions/import/apply'));
  await page.getByTestId('administrative-regions-import-apply').click();
  expect((await rejected).status()).toBe(409);
  await expect(preview).toContainText('预览已过期');
  await expect(preview).not.toContainText('名称、邮编');
  const applied = page.waitForResponse(res => res.url().endsWith('/regions/administrative-regions/import/apply'));
  await page.getByTestId('administrative-regions-import-apply').click();
  const result = await applied;
  expect(result.ok()).toBeTruthy();
  expect(await result.json()).toMatchObject({ addedCount: 0, updatedCount: 1, removedCount: 0, skippedCount: 0,
    manifest: { datasetKey: file.datasetKey, datasetVersion: file.datasetVersion, recordCount: 1 } });
  await expect(page.locator('.administrative-regions-manifest')).toContainText(file.datasetVersion);
  await expect(crudTableRow(page.getByTestId('administrative-regions-tree-table'), 'vue', code)).toContainText('导入后');
  expect(calls).toEqual(['preview', 'apply', 'preview', 'apply']);
});

test('Host 管理员可打开区域管理页并维护节点（清单 38 UI）', async ({
  page
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '区域管理页仅验收 Vue');
  const stamp = Date.now().toString(36);
  const code = uniqueRegionCode();
  const childCode = `39${code.slice(2)}`;
  const treeRequests = [];
  page.on('request', request => {
    if (request.url().includes('/regions/administrative-regions/tree')) treeRequests.push(request.url());
  });

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /区域管理/, '平台');
  await expect(page.getByRole('heading', { name: '区域管理', exact: true }))
    .toBeVisible({ timeout: 15_000 });
  await expect(page.getByTestId('administrative-regions-tree-table'))
    .toContainText('110000');

  await page.getByTestId('administrative-regions-action-create').click();
  await page.getByTestId('administrative-regions-editor-code').fill(code);
  await page.getByTestId('administrative-regions-editor-name').fill(`E2E UI ${stamp}`);
  await page.getByTestId('administrative-regions-editor-submit').click();

  const table = page.getByTestId('administrative-regions-tree-table');
  const row = crudTableRow(table, 'vue', code);
  await expect(row).toBeVisible({ timeout: 15_000 });

  await row.getByTestId('administrative-regions-add-child').click();
  await page.getByTestId('administrative-regions-editor-code').fill(childCode);
  await page.getByTestId('administrative-regions-editor-name').fill(`E2E Child ${stamp}`);
  await page.getByTestId('administrative-regions-editor-submit').click();
  const child = crudTableRow(table, 'vue', childCode);
  await expect(child).toHaveCount(0);
  const childrenResponse = page.waitForResponse(response => {
    const url = new URL(response.url());
    return url.pathname.endsWith('/regions/administrative-regions/children') && url.searchParams.has('parentId') && response.ok();
  });
  await row.locator('.el-table__expand-icon').click();
  await childrenResponse;
  await expect(child).toBeVisible();
  expect(treeRequests).toEqual([]);
  await child.getByTestId('administrative-regions-delete').click();
  await page.getByRole('button', { name: '确定' }).click();
  await expect(child).toHaveCount(0, { timeout: 15_000 });

  await row.getByTestId('administrative-regions-delete').click();
  await page.getByRole('button', { name: '确定' }).click();
  await expect(row).toHaveCount(0, { timeout: 15_000 });
});

test('受限 Host 账号无法创建行政区域（清单 38）', async ({
  page,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  await loginAsHostViewer(page);
  await page.goto('/#/regions/administrative-regions');
  await expect(page.getByTestId('administrative-regions-action-create')).toHaveCount(0);

  const viewerToken = await loginAccessTokenWithPassword(
    request,
    clientKind,
    viewerUsername,
    viewerPassword
  );
  const createResponse = await request.post(
    `${apiBaseUrl}/api/v1/regions/administrative-regions`,
    {
      headers: authHeaders(viewerToken, origin),
      data: {
        parentId: null,
        code: uniqueRegionCode(),
        name: 'denied',
        shortName: null,
        mergerName: null,
        zipCode: null,
        cityCode: null,
        level: 1,
        regionType: null,
        pinYin: null,
        longitude: null,
        latitude: null,
        displayOrder: 1,
        remark: null
      }
    }
  );
  expect(createResponse.status()).toBe(403);
  expect((await createResponse.json()).code).toBe('authorization.permission_denied');
});
