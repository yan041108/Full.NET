import { expect, test } from '@playwright/test';

const hubPath = '/hubs/notifications';

test('BFF 在两个标签原有连接上自动刷新认证并保留通知分组', async ({ page, context }) => {
  await page.goto('/');
  await page.getByTestId('login-oidc-center').click();
  await page.locator('input[name="username"]').fill('admin');
  await page.locator('input[name="password"]').fill(process.env.FULLNET_BFF_UI_PASSWORD);
  await page.locator('button[type="submit"]').first().click();
  await expect(page.locator('#main-content')).toBeVisible({ timeout: 60_000 });
  // 登录回调会切换应用外壳。两个被测标签都从已登录会话打开，避免把回调期间的临时连接当作已就绪连接。
  await page.close();
  const firstPage = await context.newPage();
  const first = observeNotifications(firstPage);
  await firstPage.goto('/');
  await expect(firstPage.locator('#main-content')).toBeVisible();
  const secondPage = await context.newPage();
  const second = observeNotifications(secondPage);
  await secondPage.goto('/');
  await expect(secondPage.locator('#main-content')).toBeVisible();

  // 初次协商的剩余时长和续期响应均来自真实 SDK 请求，不记录 Cookie、JWT 或连接令牌。
  await expect.poll(() => [first.connected(), second.connected()]).toEqual([true, true]);
  expect([first.stillOriginal(), second.stillOriginal()], '首次连接后两个标签都保持同一 WebSocket').toEqual([true, true]);
  await expect.poll(() => [first.initialExpiry(), second.initialExpiry()]).toEqual([expect.any(Number), expect.any(Number)]);
  await expect.poll(() => [first.refreshed(), second.refreshed()], { timeout: 75_000 }).toEqual([true, true]);
  await expect.poll(() => Date.now() > Math.max(first.initialExpiry(), second.initialExpiry()) + 1000, { timeout: 65_000 }).toBe(true);
  expect([first.connectionState(), second.connectionState()], '跨过旧凭据截止点后保留原连接')
    .toEqual([{ sockets: 1, closed: false }, { sockets: 1, closed: false }]);

  expect(await sendSelfProbe(firstPage)).toBe(200);
  await expect.poll(() => [first.originalProbeCount(), second.originalProbeCount()]).toEqual([1, 1]);
  expect(first.stillOriginal()).toBe(true);
  expect(second.stillOriginal()).toBe(true);

  const contextChanged = firstPage.waitForResponse(response => response.request().method() === 'PUT'
    && new URL(response.url()).pathname === '/api/v1/tenancy/context');
  const userMenu = firstPage.locator('.art-user-menu__trigger');
  await userMenu.click();
  await firstPage.getByTestId('shell-tenant-select').click();
  await firstPage.getByRole('option', { name: 'Acme Corporation', exact: true }).click();
  expect((await contextChanged).status()).toBe(204);
  await expect(firstPage.getByTestId('shell-current-context')).toHaveText('Acme Corporation');
  await expect.poll(() => first.closed() && first.replacementConnected()).toBe(true);
  expect(await sendSelfProbe(firstPage)).toBe(200);
  await expect.poll(() => first.replacementProbeCount()).toBe(1);
  // BFF 票据在标签间共享。另一个标签可重连到新租户，旧主机连接不能收到租户探针。
  expect([first.originalProbeCount(), second.originalProbeCount()]).toEqual([1, 1]);

  const signedOut = firstPage.waitForResponse(response => response.request().method() === 'POST'
    && new URL(response.url()).pathname === '/api/v1/identity/browser/logout');
  const logout = firstPage.locator('.art-user-menu__logout');
  if (!await logout.isVisible()) await userMenu.click();
  await logout.click();
  expect((await signedOut).status()).toBe(204);
  await expect.poll(() => [first.allClosed(), second.allClosed()], { timeout: 20_000 }).toEqual([true, true]);
  await expect(secondPage.getByTestId('login-oidc-center')).toBeVisible();
});

async function sendSelfProbe(page) {
  return page.evaluate(async () => {
    const session = await (await fetch('/api/v1/identity/browser/session')).json();
    return (await fetch('/api/v1/realtime/probes/self', {
      method: 'POST', headers: { 'X-CSRF-Token': session.csrfToken }
    })).status;
  });
}

function observeNotifications(page) {
  const sockets = [];
  let initialExpiry;
  let refreshedExpiry = 0;
  page.on('response', async response => {
    const pathname = new URL(response.url()).pathname;
    if (response.request().method() !== 'POST' || !response.ok()
      || (pathname !== hubPath + '/negotiate' && pathname !== hubPath + '/refresh')) return;
    const startedAt = Date.now();
    const body = await response.json().catch(() => undefined);
    if (!Number.isFinite(body?.tokenLifetimeSeconds)) return;
    const expiry = startedAt + body.tokenLifetimeSeconds * 1000;
    if (pathname.endsWith('/negotiate')) initialExpiry ??= expiry;
    else refreshedExpiry = Math.max(refreshedExpiry, expiry);
  });
  page.on('websocket', socket => {
    if (new URL(socket.url()).pathname !== hubPath) return;
    const connection = { socket, connected: false, probes: 0 };
    sockets.push(connection);
    socket.on('framereceived', ({ payload }) => {
      connection.connected = true;
      if (String(payload).includes('realtime.probe.self')) connection.probes++;
    });
  });
  return {
    connected: () => sockets[0]?.connected ?? false,
    originalProbeCount: () => sockets[0]?.probes ?? 0,
    replacementProbeCount: () => sockets.slice(1).reduce((total, { probes }) => total + probes, 0),
    initialExpiry: () => initialExpiry,
    refreshed: () => initialExpiry !== undefined && refreshedExpiry > initialExpiry + 5000,
    closed: () => sockets[0]?.socket.isClosed() ?? false,
    allClosed: () => sockets.length > 0 && sockets.every(({ socket }) => socket.isClosed()),
    replacementConnected: () => sockets.slice(1).some(({ socket, connected }) => connected && !socket.isClosed()),
    stillOriginal: () => sockets.length === 1 && !sockets[0].socket.isClosed(),
    connectionState: () => ({ sockets: sockets.length, closed: sockets[0]?.socket.isClosed() })
  };
}
