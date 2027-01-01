import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { createAiModelConfigViaApi, disableAiModelConfigViaApi } from './support/ai-real-stack.mjs';
import {
  adminOrigin,
  loginAccessTokenWithPassword,
  loginAsHostAdmin,
  loginAsHostUser,
  provisionLimitedHostUserViaApi
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';
const promptsPath = '/api/v1/ai/prompts';

test('Prompt 只读角色不能发布，管理员以键盘确认发布和回滚', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const { clientKind } = testInfo.project.metadata;
  test.skip(!['localhost', '127.0.0.1', '[::1]'].includes(new URL(apiBaseUrl).hostname), '仅在本地测试栈登记 Prompt 夹具');
  const suffix = randomUUID().slice(0, 8);
  const name = `Prompt 版本 ${suffix}`;
  const { response: modelResponse, accessToken } = await createAiModelConfigViaApi(request, clientKind, {
    tenantId: null,
    name,
    providerKey: 'ollama',
    endpointBaseUrl: 'https://provider.test',
    modelId: 'prompt-metadata-only',
    apiKey: null,
    isDefault: false,
    isEnabled: true
  });
  expect(modelResponse.status()).toBe(201);
  const model = await modelResponse.json();
  const headersFor = token => ({ Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) });
  const runRequests = [];
  await page.route('**/api/v1/ai/agent/runs', route => {
    if (route.request().method() !== 'POST') return route.continue();
    runRequests.push(route.request().method());
    return route.abort();
  });

  try {
    const body = { modelConfigId: model.id, languageTag: 'zh-CN', template: '第一版 {{input}}', inputTokenLimit: 100, outputTokenLimit: 100 };
    const created = await request.post(`${apiBaseUrl}${promptsPath}`, {
      headers: headersFor(accessToken), data: { clientRequestId: randomUUID(), name, body }
    });
    expect(created.status()).toBe(201);
    const catalog = await created.json();
    const root = `${promptsPath}/${catalog.id}`;
    const listResponse = await request.get(`${apiBaseUrl}${root}/versions`, { headers: headersFor(accessToken) });
    expect(listResponse.status()).toBe(200);
    const [version] = (await listResponse.json()).items;
    expect(version).toMatchObject({ version: 1, wasPublished: false });

    const limited = await provisionLimitedHostUserViaApi(request, clientKind, {
      roleCode: `e2e-prompt-read-${suffix}`,
      username: `e2e-prompt-read-${suffix}`,
      permissionCodes: ['identity.navigation.read', 'platform.dashboard.read', 'ai.agent_runs.read', 'ai.prompts.read']
    });
    const readerToken = await loginAccessTokenWithPassword(request, clientKind, limited.username, limited.password);
    const denied = await request.post(`${apiBaseUrl}${root}/publish`, {
      headers: headersFor(readerToken), data: { revision: catalog.revision, versionId: version.id }
    });
    expect(denied.status()).toBe(403);
    expect((await denied.json()).code).toBe('authorization.permission_denied');

    const panel = page.getByTestId('prompt-panel');
    async function openCatalog() {
      await page.goto('/#/ai/agent-runs');
      await panel.getByTestId('prompt-refresh').press('Enter');
      await panel.getByTestId('prompt-catalog').selectOption(catalog.id);
      await expect(panel.getByTestId('prompt-version')).toContainText('第一版 {{input}}');
    }

    await loginAsHostUser(page, limited.username, limited.password);
    await page.setViewportSize({ width: 390, height: 844 });
    await openCatalog();
    await expect(panel.getByTestId('prompt-version')).toContainText('草稿');
    await expect(panel.getByTestId('prompt-publish')).toHaveCount(0);
    expect((await new AxeBuilder({ page }).include('[data-testid="prompt-panel"]').withTags(['wcag2a', 'wcag2aa']).analyze()).violations).toEqual([]);
    expect(await panel.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true);

    await page.setViewportSize({ width: 1280, height: 900 });
    await loginAsHostAdmin(page);
    await openCatalog();
    const dialog = page.getByRole('dialog', { name: 'Prompt 版本', exact: true });
    const publish = panel.getByTestId('prompt-publish');
    const writes = [];
    page.on('request', prepared => {
      const pathname = new URL(prepared.url()).pathname;
      if (prepared.method() === 'POST' && pathname.startsWith(`${root}/`)) writes.push(pathname);
    });
    await publish.press('Enter');
    await expect(dialog).toContainText(version.bodyHash);
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await expect(panel.getByTestId('prompt-version')).toContainText('草稿');
    expect(writes).toEqual([]);

    async function confirmMutation(button, operation, template) {
      await expect(button).toBeEnabled();
      await button.press('Enter');
      const confirmation = dialog.filter({ hasText: template });
      await expect(confirmation).toBeVisible();
      const result = page.waitForResponse(response => response.request().method() === 'POST'
        && new URL(response.url()).pathname === `${root}/${operation}`);
      await confirmation.getByRole('button', { name: '确定', exact: true }).press('Enter');
      const response = await result;
      expect(response.status()).toBe(200);
      await expect(dialog).toHaveCount(0);
      return response.json();
    }

    const published = await confirmMutation(publish, 'publish', '第一版 {{input}}');
    expect(published.activeVersionId).toBe(version.id);
    await expect(panel.getByTestId('prompt-version')).toContainText('当前发布');
    await panel.getByTestId('prompt-model').fill(model.id);
    await panel.getByTestId('prompt-template').fill('第二版 {{input}}');
    const appendResult = page.waitForResponse(response => response.request().method() === 'POST'
      && new URL(response.url()).pathname === `${root}/versions`);
    await panel.getByTestId('prompt-append').press('Enter');
    expect((await appendResult).status()).toBe(200);
    const second = panel.getByTestId('prompt-version').filter({ hasText: '第二版 {{input}}' });
    const secondPublished = await confirmMutation(second.getByTestId('prompt-publish'), 'publish', '第二版 {{input}}');
    expect(secondPublished.activeVersionId).not.toBe(version.id);
    const first = panel.getByTestId('prompt-version').filter({ hasText: '第一版 {{input}}' });
    expect((await confirmMutation(first.getByTestId('prompt-rollback'), 'rollback', '第一版 {{input}}')).activeVersionId).toBe(version.id);
    await expect(first).toContainText('当前发布');
    await expect(second).toContainText('曾发布');
    expect(writes).toEqual(['publish', 'versions', 'publish', 'rollback'].map(operation => `${root}/${operation}`));
    expect(runRequests).toEqual([]);
  } finally {
    const disabled = await disableAiModelConfigViaApi(request, clientKind, model.id);
    expect.soft(disabled.status()).toBe(200);
  }
});
