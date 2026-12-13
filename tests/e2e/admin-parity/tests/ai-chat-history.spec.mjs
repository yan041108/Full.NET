import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';

const id = n => '019bc2b1-2a40-7cc3-8992-' + String(n).padStart(12, '0');
const time = '2026-12-12T03:00:00Z';
const base = '/api/v1/ai/chat/sessions';

async function setup(page, tenantId, publishChat = true) {
  const reads = [];
  const unexpected = [];
  page.on('pageerror', error => unexpected.push(error.message));
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await mockAuthenticatedRefresh(page, route => route.fulfill({ json: {
    accessToken: 'local-history', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
  } }));
  await page.route('**/api/v1/me', route => route.fulfill({ json: {
    id: id(1), username: 'owner', displayName: '当前用户', tenantId, actorScope: 'host',
    scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
    sessionId: id(2), passwordChangeRequired: false, preferredLocale: 'zh-CN', profileVersion: 1,
    permissions: ['identity.navigation.read', 'platform.dashboard.read', 'ai.chat.sessions.read',
      ...(tenantId ? ['ai.models.read', 'ai.chat.messages.send', 'ai.chat.sessions.create', 'ai.chat.sessions.delete',
        'ai.chat.messages.cancel', 'ai.chat.sessions.update'] : [])]
  } }));
  const navigation = [{ id: 'overview', parentId: null, routeName: 'overview', path: '/', componentKey: 'overview',
    title: '工作台', caption: '工作台', icon: 'dashboard', order: 1, requiredPermission: 'platform.dashboard.read', children: [] }];
  if (publishChat) navigation.push({ id: 'chat', parentId: null, routeName: 'ai-chat', path: '/ai/chat',
    componentKey: 'ai-chat', title: 'AI 对话', caption: '历史', icon: 'chat', order: 2,
    requiredPermission: 'ai.chat.sessions.read', children: [] });
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
  await page.route('**/api/v1/tenancy/available', route => route.fulfill({ json: [] }));
  await page.route('**/api/v1/platform/host-dashboard-summary', route => route.fulfill({ json: {
    activeTenantCount: 0, onlineSessionCount: 1, todayRequestCount: 0, todayErrorRate: 0,
    recentActivities: [], accessTrafficTrend: null, businessEntries: []
  } }));
  const sessions = Array.from({ length: 51 }, (_, index) => ({
    id: id(index + 100), tenantId, ownerUserId: id(1), modelConfigId: id(3), modelName: '历史模型',
    title: '历史会话 ' + (index + 1), messageCount: 2, lastMessageAtUtc: time, createdAtUtc: time, updatedAtUtc: null, version: 1
  }));
  await page.route('**/api/v1/ai/**', route => {
    const url = new URL(route.request().url());
    const session = sessions.find(item => url.pathname === base + '/' + item.id);
    if (route.request().method() !== 'GET' || (!session && url.pathname !== base)) {
      unexpected.push(route.request().method() + ' ' + url.pathname);
      return route.abort();
    }
    reads.push(url);
    if (!session) {
      const number = Number(url.searchParams.get('page'));
      return route.fulfill({ json: { items: sessions.slice((number - 1) * 50, number * 50),
        page: number, pageSize: 50, total: sessions.length } });
    }
    const older = url.searchParams.has('beforeMessageId');
    return route.fulfill({ json: { ...session, isGenerating: false, hasOlderMessages: !older, messages: [{
      id: id(older ? 8 : 9), sessionId: session.id, roleKey: 'user', statusKey: 'completed',
      content: (older ? '之前的问题' : '最近的问题') + ' · ' + session.title,
      promptTokens: null, completionTokens: null, createdAtUtc: older ? '2026-12-12T02:00:00Z' : time
    }] } });
  });
  await page.goto('/');
  await expect(page.locator('.art-header__setting-btn')).toBeVisible();
  return { reads, unexpected };
}

test('AI 历史未发布导航时不显示入口，不预取会话', async ({ page }) => {
  const { reads, unexpected } = await setup(page, null, false);
  await expect(page.locator('.art-header__chat-btn, .art-chat-drawer')).toHaveCount(0);
  expect(reads).toHaveLength(0);
  expect(unexpected).toEqual([]);
});

test('AI 历史暂时失败可重试，服务端撤权立即清空已读内容', async ({ page }) => {
  const { unexpected } = await setup(page, id(4));
  await page.locator('.art-header__chat-btn').click();
  const view = page.locator('.ai-chat-view');
  const messages = view.locator('.ai-chat-message p');
  await expect(messages).toHaveText(['最近的问题 · 历史会话 1']);
  const endpoint = '**' + base + '/' + id(100);
  const reject = status => page.route(endpoint, route => route.fulfill({
    status, contentType: 'application/problem+json',
    json: { status, title: '会话读取失败', code: 'ai.chat.read_failed', type: 'about:blank' }
  }), { times: 1 });
  const refresh = view.getByTestId('ai-chat-refresh');
  await reject(503);
  const failure = page.waitForResponse(res => res.status() === 503 && res.url().endsWith(id(100)));
  await refresh.click();
  await failure;
  await expect(refresh).toBeEnabled();
  await expect(messages).toHaveCount(1);
  await reject(403);
  await refresh.click();
  await expect(view.locator('.ai-chat-message, .ai-chat-session-item')).toHaveCount(0);
  await view.locator('.ai-chat-sidebar .el-button').click();
  await expect(messages).toHaveText(['最近的问题 · 历史会话 1']);
  expect(unexpected).toEqual([]);
});

for (const width of [1440, 390]) {
  test('AI 历史本人只读、翻页与更早消息 ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const tenantId = width === 390 ? id(4) : null;
    const { reads, unexpected } = await setup(page, tenantId);
    const button = page.locator('.art-header__chat-btn');
    await expect(button).toHaveAccessibleName(tenantId ? '我的 AI 对话历史' : 'AI 对话');
    await expect(button).toBeInViewport();
    expect(reads).toHaveLength(0);
    await button.press('Enter');
    await expect(page).toHaveURL(/#\/ai\/chat$/);
    const view = page.locator('.ai-chat-view');
    const messages = view.locator('.ai-chat-message p');
    await expect(messages).toHaveText(['最近的问题 · 历史会话 1']);
    await expect(page.locator('.art-chat-drawer')).toHaveCount(0);
    await expect(view.locator('textarea, .ai-chat-sidebar-actions, [data-testid="ai-chat-stop"]')).toHaveCount(0);
    await view.getByTestId('ai-chat-older').click();
    await expect(messages).toHaveText(['之前的问题 · 历史会话 1', '最近的问题 · 历史会话 1']);
    expect(reads.at(-1).searchParams.get('beforeCreatedAtUtc')).toBe(time);
    expect(reads.at(-1).searchParams.get('beforeMessageId')).toBe(id(9));
    await view.getByTestId('ai-chat-more').click();
    await expect(view.locator('.ai-chat-session-item')).toHaveCount(51);
    await expect(messages).toHaveCount(2);
    await view.getByText('历史会话 51', { exact: true }).click();
    await expect(messages).toHaveText(['最近的问题 · 历史会话 51']);
    await expect(view.getByTestId('ai-chat-more')).toHaveCount(0);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBeTruthy();
    expect(unexpected).toEqual([]);
  });
}
