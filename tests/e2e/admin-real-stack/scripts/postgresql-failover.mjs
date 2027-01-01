import assert from 'node:assert/strict';
import { mkdtemp, rm } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { createInterface } from 'node:readline';
import { pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

// 标准输出只用于跟三节点夹具同步。诊断仅输出路径和状态，禁止输出令牌、请求头或表单。
const input = createInterface({ input: process.stdin });
const commands = input[Symbol.asyncIterator]();
const { origin, api, username, password, id, oidc, rotate, lostReply } = JSON.parse((await commands.next()).value);
assert.match(origin, oidc ? /^https:\/\/localhost:\d+$/ : /^http:\/\/localhost:\d+$/);
assert.ok(/^http:\/\/127\.0\.0\.1:\d+\/?$/.test(api) ||
  oidc && /^https:\/\/localhost:\d+\/?$/.test(api));
const root = resolve('ui/admin');
const require = createRequire(join(root, 'package.json'));
const { createServer } = await import(pathToFileURL(require.resolve('vite')));
Object.assign(process.env, {
  VITE_API_PROXY_TARGET: api, VITE_API_BASE_URL: '', VITE_REALTIME_ENABLED: 'false',
  VITE_IDENTITY_AUTH_MODE: oidc ? 'oidc-center' : 'legacy',
  VITE_BFF_CALLBACK_PROXY_TARGET: api, VITE_IDENTITY_OIDC_CLIENT_ID: 'fullnet-admin-bff'
});
const cacheDir = await mkdtemp(join(tmpdir(), 'fullnet-ha-vite-'));
let browser, server;
const results = [];
try {
  server = await createServer({
    root, logLevel: 'silent', cacheDir,
    server: { host: '127.0.0.1', port: Number(new URL(origin).port), strictPort: true, hmr: false }
  });
  await server.listen();
  browser = await chromium.launch({ channel: process.env.GITHUB_ACTIONS ? undefined : 'msedge' });
  const page = await browser.newPage({ locale: 'zh-CN', ignoreHTTPSErrors: oidc });
  page.setDefaultTimeout(lostReply ? 60000 : 30000);
  const probe = page.getByTestId('load-current-user');
  const reconnect = page.getByRole('button', { name: '重新连接', exact: true });
  const me = '/api/v1/me';
  const dashboard = '/api/v1/platform/host-dashboard-summary';
  const refresh = oidc ? '/api/v1/identity/browser/session' : '/api/v1/auth/refresh';
  const wait = path => page.waitForResponse(response => new URL(response.url()).pathname === path);
  const observeOutage = async () => {
    if (!oidc) return Promise.all([wait(me), wait(refresh), probe.click()]);
    // 原页面直接进入恢复状态。仍无主时手动重连一次，不能跳回登录或重放工作台请求。
    const [denied] = await Promise.all([wait(me), probe.click()]);
    assert.equal(denied.status(), 503);
    assert.equal((await denied.json()).code, 'identity.browser.session_unavailable');
    await reconnect.waitFor();
    assert.equal(await page.locator('.art-admin-shell, input[name="password"]').count(), 0);
    assert.ok(!results.some(([path]) => path === refresh));
    // 轮换期间的首次重连由夹具在新主库就绪、票据状态已知后触发。
    if (rotate) return [denied];
    const [failed] = await Promise.all([wait(refresh), reconnect.click()]);
    assert.equal(failed.status(), 503);
    assert.equal((await failed.json()).code, 'identity.browser.session_unavailable');
    return [denied, failed];
  };
  page.on('response', response => {
    const path = new URL(response.url()).pathname;
    if (path.startsWith('/api/v1/') || path === '/connect/authorize') results.push([path, response.status()]);
  });

  await page.goto(origin + '/#/login');
  if (oidc) await page.getByTestId('login-oidc-center').click({ timeout: 60000 });
  await page.locator('input[name="username"]').fill(username);
  const field = page.locator('input[name="password"]');
  await field.fill(password);
  const [before, first] = await Promise.all([wait(me), wait(dashboard),
    oidc ? page.locator('button[type="submit"]').first().click() : field.press('Enter')]);
  assert.equal(before.status(), 200);
  assert.equal(first.status(), 200);
  const user = await before.json();
  assert.equal(user.id, id);
  if (oidc) {
    assert.ok(results.some(([path, code]) => path === '/api/v1/identity/browser/callback' && code === 302));
    assert.ok(user.sessionId);
    const cookie = (await page.context().cookies()).find(item => item.name === '__Host-fullnet-browser');
    assert.ok(cookie?.httpOnly && cookie.secure && cookie.sameSite === 'Lax');
  }
  await probe.waitFor();
  results.length = 0;
  let documentLoads = 0;
  page.on('request', request => { if (request.resourceType() === 'document') documentLoads++; });
  console.log('ready');

  assert.equal((await commands.next()).value, rotate ? 'rotate' : 'stopped');
  const [denied, failed] = await observeOutage();
  if (!oidc) assert.equal(denied.status(), 401);
  if (!rotate) assert.ok([500, 502, 503, 504].includes(failed.status()));
  await reconnect.waitFor();
  assert.equal(await page.locator('.art-admin-shell, input[name="password"]').count(), 0);
  console.log('unavailable');

  assert.equal((await commands.next()).value, 'recovered');
  if (rotate && !lostReply) {
    const [denied, branding] = await Promise.all([
      wait(refresh), wait('/api/v1/tenancy/branding/current'), reconnect.click()
    ]);
    assert.equal(denied.status(), 401);
    assert.equal((await denied.json()).code, 'identity.browser.session_unavailable');
    assert.equal(branding.status(), 200);
    assert.ok(!(await page.context().cookies()).some(item => item.name === '__Host-fullnet-browser'));
    await page.getByTestId('login-oidc-center').waitFor();
    assert.equal(await page.locator('.art-admin-shell, .session-recovery').count(), 0);
    assert.equal(documentLoads, 0);
    assert.deepEqual(results.filter(([path]) => [me, refresh, dashboard, '/connect/authorize',
      '/api/v1/identity/browser/login', '/api/v1/auth/refresh'].includes(path)), [[me, 503], [refresh, 401]]);
    console.log('rejected');
  } else {
    const [renewed, after, second] = await Promise.all([wait(refresh), wait(me), wait(dashboard), reconnect.click()]);
    assert.equal(renewed.status(), 200);
    assert.equal(after.status(), 200);
    const restored = await after.json();
    assert.ok(!await renewed.request().headerValue('authorization'));
    if (oidc) {
      assert.equal(renewed.request().method(), 'GET');
      assert.deepEqual(Object.keys(await renewed.json()).sort(), ['csrfToken', 'expiresAtUtc']);
      assert.ok(!await after.request().headerValue('authorization'));
      assert.ok(restored.sessionId === user.sessionId);
      assert.ok(!results.some(([path]) => ['/api/v1/identity/browser/login', '/connect/authorize', '/api/v1/auth/refresh'].includes(path)));
    } else assert.ok(await renewed.request().headerValue('x-csrf-token'));
    assert.ok(await renewed.request().headerValue('cookie'));
    assert.equal(second.status(), 200);
    assert.equal(restored.id, id);
    await probe.waitFor();
    assert.equal(await reconnect.count(), 0);
    assert.equal(documentLoads, 0);
    assert.deepEqual(results.filter(([path]) => path === refresh).map(([, status]) => status),
      lostReply ? [200] : [failed.status(), 200]);
    assert.deepEqual(results.filter(([path]) => path === me).map(([, status]) => status), [denied.status(), 200]);
    assert.ok(results.some(([path, status]) => path === '/api/v1/navigation' && status === 200));
    assert.ok(!results.some(([path]) => path === '/api/v1/auth/login'));
    console.log('restored');
  }
} catch (error) {
  // Playwright 的原始异常可能附带授权回调地址，仅保留异常类别与本脚本中的位置。
  const location = error.stack?.match(/postgresql-failover\.mjs:\d+:\d+/)?.[0];
  console.error(error.name, location);
  process.exitCode = 1;
} finally {
  console.error('Vue', JSON.stringify(results));
  input.close();
  await browser?.close();
  await server?.close();
  await rm(cacheDir, { recursive: true, force: true });
}
