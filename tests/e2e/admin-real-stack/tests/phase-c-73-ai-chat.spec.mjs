import { expect, test } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { clickMainNavLink, loginAsHostAdmin } from './support/real-stack-auth.mjs';
import {
  cancelAiChatGenerationViaApi,
  createAiChatSessionViaApi,
  createAiModelConfigViaApi,
  disableAiModelConfigViaApi,
  getAiChatSessionViaApi,
  listAiChatSessionsViaApi,
  streamAiChatMessageViaApi
} from './support/ai-real-stack.mjs';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function requireVue(clientKind) {
  test.skip(clientKind === 'layui', 'AI 对话页仅 Vue 交付线');
}

test('API：会话列表、缺失会话与取消/流式端点契约（清单 73）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);

  const { response: listResponse } = await listAiChatSessionsViaApi(request, clientKind);
  expect(listResponse.ok()).toBeTruthy();
  const pageResult = await listResponse.json();
  expect(Array.isArray(pageResult.items)).toBeTruthy();

  const missingId = randomUUID();
  const { response: getMissing } = await getAiChatSessionViaApi(request, clientKind, missingId);
  expect(getMissing.status()).toBe(404);

  const { response: cancelMissing } = await cancelAiChatGenerationViaApi(
    request,
    clientKind,
    missingId
  );
  expect(cancelMissing.status()).toBe(404);

  const { response: streamMissing } = await streamAiChatMessageViaApi(
    request,
    clientKind,
    missingId,
    { content: 'hello' }
  );
  expect(streamMissing.status()).toBe(404);
  expect((await streamMissing.json()).code).toBe('ai.chat_session.not_found');

  const { response: createInvalid } = await createAiChatSessionViaApi(request, clientKind, {
    modelConfigId: randomUUID(),
    title: null
  });
  expect(createInvalid.status()).toBe(400);
  expect((await createInvalid.json()).code).toBe('ai.model_config.unavailable');
});

test('UI：AI 对话页入口（清单 73）', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);
  test.setTimeout(90_000);

  await loginAsHostAdmin(page);
  const shortcut = page.locator('.art-header__chat-btn');
  await expect(shortcut).toHaveAccessibleName('AI 对话');
  const history = page.waitForResponse(response => response.request().method() === 'GET'
    && new URL(response.url()).pathname === '/api/v1/ai/chat/sessions');
  await shortcut.click();
  expect((await history).status()).toBe(200);
  await expect(page.locator('.art-chat-drawer')).toHaveCount(0);
  await expect(page.getByTestId('ai-chat-create')).toBeVisible();
  await clickMainNavLink(page, /工作台/);
  await clickMainNavLink(page, /AI 对话/);

  await expect(page.getByRole('heading', { name: 'AI 对话', exact: true })).toBeVisible({
    timeout: 20_000
  });
  await expect(page.getByTestId('ai-chat-create')).toBeVisible();
  await expect(page.getByText('403', { exact: true })).toHaveCount(0);
});

test('UI：宿主空会话新建、重命名和删除，始终不请求生成', async ({ page, request }, testInfo) => {
  const { clientKind } = testInfo.project.metadata;
  requireVue(clientKind);
  const origin = new URL(process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149');
  test.skip(!['localhost', '127.0.0.1', '[::1]'].includes(origin.hostname), '仅在本地隔离栈登记测试配置');
  const suffix = randomUUID().slice(0, 8);
  const name = '历史验证-' + suffix;
  const title = '重命名-' + suffix;
  const { response } = await createAiModelConfigViaApi(request, clientKind, {
    tenantId: null, name, providerKey: 'ollama', endpointBaseUrl: 'https://provider.test',
    modelId: 'history-only', apiKey: null, organizationId: null, isDefault: false, isEnabled: true
  });
  expect(response.status()).toBe(201);
  const model = await response.json();
  let cleanupToken;
  try {
    const base = '/api/v1/ai/chat/sessions';
    const writes = [];
    await page.route('**/api/v1/ai/**', route => {
      const req = route.request();
      const path = new URL(req.url()).pathname;
      if (req.method() === 'GET') return route.continue();
      writes.push(req.method() + ' ' + path);
      // 只放行会话元数据操作，即使出现意外的发送请求也不会进入生成管道。
      return (path === base || /^\/api\/v1\/ai\/chat\/sessions\/[a-f0-9-]+$/i.test(path))
        ? route.continue() : route.abort();
    });
    const wait = (method, path) => page.waitForResponse(res =>
      res.request().method() === method && new URL(res.url()).pathname === path);
    await loginAsHostAdmin(page);
    await page.locator('.art-header__chat-btn').click();
    await page.locator('.ai-chat-sidebar .el-select').click();
    await page.getByRole('option', { name, exact: true }).click();
    const creating = wait('POST', base);
    await page.getByTestId('ai-chat-create').click();
    const created = await creating;
    expect(created.status()).toBe(201);
    const session = await created.json();
    expect(session.modelConfigId).toBe(model.id);
    expect(session.messages).toEqual([]);
    const detail = base + '/' + session.id;
    const dialog = page.locator('.el-message-box:visible');
    await page.getByTestId('ai-chat-rename').click();
    await dialog.locator('input').fill(title);
    const saving = wait('PUT', detail);
    await dialog.locator('.el-button--primary').click();
    expect((await saving).status()).toBe(200);
    await expect(page.locator('.ai-chat-header h2')).toHaveText(title);
    await page.reload();
    await expect(page.locator('.ai-chat-header h2')).toHaveText(title);
    await page.getByTestId('ai-chat-delete').click();
    await expect(dialog).toContainText(title);
    await dialog.locator('.el-button:not(.el-button--primary)').click();
    await expect(dialog).toHaveCount(0);
    await expect(page.locator('.ai-chat-header h2')).toHaveText(title);
    await page.getByTestId('ai-chat-delete').click();
    const deleting = wait('DELETE', detail);
    await dialog.locator('.el-button--primary').click();
    expect(await (await deleting).json()).toBe(true);
    await expect(page.locator('.ai-chat-session-item').filter({ hasText: title })).toHaveCount(0);
    // 浏览器重新登录会使准备数据时的会话失效，读回与停用使用此后的同一有效会话。
    const missing = await getAiChatSessionViaApi(request, clientKind, session.id);
    cleanupToken = missing.accessToken;
    expect(missing.response.status()).toBe(404);
    expect(writes).toEqual(['POST ' + base, 'PUT ' + detail, 'DELETE ' + detail]);
  } finally {
    const disabled = await disableAiModelConfigViaApi(request, clientKind, model.id, cleanupToken);
    expect.soft(disabled.status()).toBe(200);
  }
});
