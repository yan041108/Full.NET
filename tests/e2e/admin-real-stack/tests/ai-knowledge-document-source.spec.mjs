import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import {
  adminOrigin,
  loginAccessTokenWithPassword,
  loginAsHostAdmin,
  loginAsHostUser,
  loginHostAdminAccessToken,
  provisionLimitedHostUserViaApi
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

test('知识文档元数据与来源独立授权，移动端按版本读取原文', async ({ request, page }, testInfo) => {
  test.setTimeout(90_000);
  test.skip(!['localhost', '127.0.0.1', '[::1]'].includes(new URL(apiBaseUrl).hostname), '仅在本地测试栈上传合成来源');
  const { clientKind } = testInfo.project.metadata;
  const label = randomUUID().slice(0, 8);
  const title = `来源版本 ${label}`;
  const reader = await provisionLimitedHostUserViaApi(request, clientKind, {
    roleCode: `e2e-source-list-${label}`,
    username: `e2e-source-list-${label}`,
    permissionCodes: ['identity.navigation.read', 'platform.dashboard.read', 'ai.knowledge_bases.read',
      'ai.knowledge_documents.read', 'ai.knowledge_documents.versions_read']
  });
  const headersFor = token => ({ Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) });
  const admin = await loginHostAdminAccessToken(request, clientKind);
  const headers = headersFor(admin);
  const baseResponse = await request.post(`${apiBaseUrl}/api/v1/ai/knowledge-bases`, {
    headers, data: { name: title, description: null }
  });
  expect(baseResponse.status()).toBe(201);
  const catalog = await baseResponse.json();
  const basePath = `${apiBaseUrl}/api/v1/ai/knowledge-bases/${catalog.id}`;
  const docResponse = await request.post(`${basePath}/documents`, { headers, data: { title, description: null } });
  expect(docResponse.status()).toBe(201);
  const doc = await docResponse.json();
  const docPath = `${basePath}/documents/${doc.id}`;

  const sources = [
    { file: 'source-v1.txt', text: `第一版原文 ${label}` },
    { file: 'source-v2.txt', text: `第二版原文 ${label}` }
  ];
  for (const [index, source] of sources.entries()) {
    const query = new URLSearchParams({ version: String(doc.version + index), requestKey: randomUUID(), fileName: source.file });
    const upload = await request.post(`${docPath}/versions?${query}`, {
      headers: { ...headers, 'Content-Type': 'text/plain; charset=utf-8' }, data: Buffer.from(source.text, 'utf8')
    });
    expect(upload.status()).toBe(202);
    const imported = await upload.json();
    expect(imported.state).toBe('completed');
    source.url = `${docPath}/versions/${imported.versionId}/source`;
  }
  const baseGrant = await request.put(`${basePath}/members`, {
    headers, data: { userIds: [reader.userId], version: catalog.version }
  });
  expect(baseGrant.status()).toBe(200);
  const docGrant = await request.put(`${docPath}/members`, {
    headers, data: { userIds: [reader.userId], version: doc.version + sources.length }
  });
  expect(docGrant.status()).toBe(200);

  const readerToken = await loginAccessTokenWithPassword(request, clientKind, reader.username, reader.password);
  const list = await request.get(`${docPath}/versions`, { headers: headersFor(readerToken) });
  expect(list.status()).toBe(200);
  expect((await list.json()).items.map(version => version.originalFileName)).toEqual(['source-v2.txt', 'source-v1.txt']);
  const denied = await request.get(sources[0].url, { headers: headersFor(readerToken) });
  expect(denied.status()).toBe(403);
  expect((await denied.json()).code).toBe('authorization.permission_denied');

  const versions = page.getByRole('dialog', { name: '文件版本', exact: true });
  async function openVersions() {
    await page.goto(`/#/ai/knowledge-documents?knowledgeBaseId=${catalog.id}`);
    await page.getByRole('row').filter({ hasText: title }).getByTestId('knowledge-versions').press('Enter');
    for (const source of sources) await expect(versions.getByRole('row').filter({ hasText: source.file })).toBeVisible();
  }

  await loginAsHostUser(page, reader.username, reader.password);
  await openVersions();
  await expect(versions.getByTestId('knowledge-source')).toHaveCount(0);

  await loginAsHostAdmin(page);
  await page.setViewportSize({ width: 390, height: 844 });
  await openVersions();
  const preview = page.getByTestId('knowledge-source-dialog');
  for (const source of sources) {
    await versions.getByRole('row').filter({ hasText: source.file }).getByTestId('knowledge-source').press('Enter');
    await expect(preview).toBeVisible();
    const received = page.waitForResponse(response => new URL(response.url()).pathname === new URL(source.url).pathname);
    await preview.getByRole('button', { name: '读取授权来源', exact: true }).press('Enter');
    const response = await received;
    expect(response.status()).toBe(200);
    expect(response.headers()['cache-control']).toContain('no-store');
    await expect(preview.getByTestId('knowledge-source-text')).toHaveText(source.text);
    // 等待弹窗进场动画完成，以最终可读状态检查颜色对比度。
    await page.evaluate(async () => {
      const animations = document.getAnimations().filter(animation => Number.isFinite(animation.effect?.getComputedTiming().endTime));
      await Promise.all(animations.map(animation => animation.finished.catch(() => {})));
    });
    const accessibility = await new AxeBuilder({ page })
      .include('[data-testid="knowledge-source-dialog"]').withTags(['wcag2a', 'wcag2aa']).analyze();
    expect(accessibility.violations).toEqual([]);
    await preview.getByRole('button', { name: '取消', exact: true }).press('Enter');
    await expect(preview).toBeHidden();
    await expect(preview.getByTestId('knowledge-source-text')).toHaveCount(0);
  }
});
