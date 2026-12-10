/** 对实际部署做小范围验收；秘密只经 SSH 进入内存，不进入报告、截图或命令行。 */
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import path from 'node:path';
import https from 'node:https';
import { isIP } from 'node:net';

const [repository, host, output, mode = 'prepare'] = process.argv.slice(2);
assert.equal(isIP(host), 4);
const ssh = `dai27@${host}`;
const origin = `https://${host}`;
await mkdir(output, { recursive: true });
const require = createRequire(path.join(repository, 'tests/e2e/admin-real-stack/package.json'));
const { chromium, request, expect } = require('@playwright/test');
const ca = execFileSync('ssh.exe', [ssh, 'sudo cat /etc/fullnet/certificates/application-ca.pem']);
await writeFile(path.join(output, 'FullNET-internal-ca.pem'), ca);
await new Promise((resolve, reject) => {
  https.get(origin, { ca }, response => { assert.equal(response.statusCode, 200); response.resume(); response.on('end', resolve); }).on('error', reject);
});
const unrelatedCa = execFileSync('ssh.exe', [ssh, 'sudo cat /etc/mysql/fullnet-tls/ca.pem']);
await assert.rejects(new Promise((resolve, reject) => {
  https.get(origin, { ca: unrelatedCa }, response => { response.resume(); resolve(); }).on('error', reject);
}), error => /CERT|SELF_SIGNED|ISSUER|LEAF_SIGNATURE/.test(error.code ?? ''), '错误 CA 必须被拒绝');
const secrets = JSON.parse(execFileSync('ssh.exe', [ssh, 'sudo cat /etc/fullnet/secrets/application.json'], { encoding: 'utf8' }));
let password = secrets.administratorPassword ?? secrets.bootstrapPassword;
const api = await request.newContext({ baseURL: origin, extraHTTPHeaders: { Origin: origin } });
const protectedResponse = await api.get('/api/v1/me');
assert.equal(protectedResponse.status(), 401);
const login = await api.post('/api/v1/auth/login', { data: { username: secrets.bootstrapUsername, password } });
if (!login.ok()) throw new Error(`API 登录失败：${login.status()} ${(await login.json()).code}`);
let token = (await login.json()).accessToken;
const me = await api.get('/api/v1/me', { headers: { Authorization: `Bearer ${token}` } });
assert.equal(me.status(), 200);
const profile = await me.json();
if (profile.passwordChangeRequired) {
  const csrf = (await api.storageState()).cookies.find(cookie => cookie.name === 'fullnet-csrf')?.value;
  assert.ok(csrf);
  const next = 'Fn!' + randomBytes(30).toString('base64url');
  const changed = await api.post('/api/v1/me/password', { data: { currentPassword: password, newPassword: next },
    headers: { Authorization: `Bearer ${token}`, 'X-CSRF-Token': decodeURIComponent(csrf) } });
  if (!changed.ok()) throw new Error(`首次改密失败：${changed.status()} ${(await changed.json()).code}`);
  execFileSync('ssh.exe', [ssh, 'sudo python3 /usr/local/lib/fullnet/Store-AdministratorPassword.py'], { input: JSON.stringify(next) });
  password = next;
}
await api.dispose();
const fingerprint = execFileSync('ssh.exe', [ssh, 'sudo openssl x509 -in /etc/fullnet/certificates/web.pem -pubkey -noout | openssl pkey -pubin -outform DER | openssl dgst -sha256 -binary | openssl base64 -A'], { encoding: 'utf8' }).trim();
// 只为本次已独立验证 CA/IP 的服务证书设置浏览器指纹例外，不关闭全局证书验证。
const browser = await chromium.launch({ channel: 'msedge', headless: true, args: [`--ignore-certificate-errors-spki-list=${fingerprint}`] });
const context = await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'zh-CN' });
const page = await context.newPage();
const failures = [];
page.on('pageerror', error => failures.push(error.message));
page.on('request', current => {
  if (current.url().startsWith(origin + '/api/')) {
    const authorization = current.headers().authorization;
    if (authorization?.startsWith('Bearer ')) token = authorization.slice(7);
  }
});
try {
  await page.goto(origin + '/#/login', { waitUntil: 'networkidle' });
  await expect(page.locator('#login-username')).toBeVisible();
  await page.locator('#login-username').fill(secrets.bootstrapUsername);
  await page.locator('#login-password').fill(password);
  const authenticated = page.waitForResponse(response => new URL(response.url()).pathname === '/api/v1/auth/login');
  await page.getByRole('button', { name: '进入控制台' }).click();
  const result = await authenticated;
  if (!result.ok()) throw new Error(`UI 登录失败：${result.status()} ${(await result.json()).code}`);
  token = (await result.json()).accessToken;
  await expect(page.getByRole('navigation', { name: '主导航' })).toBeVisible({ timeout: 60000 });
  await page.waitForLoadState('networkidle');
  // 后台外壳在状态页也会显示，必须单独核对真实登录落点。
  await expect(page).not.toHaveURL(/#\/(?:login|403|404|500)(?:[/?]|$)/);
  await expect(page.locator('.status-view')).toHaveCount(0);
  await page.screenshot({ path: path.join(output, 'desktop.png'), fullPage: true, animations: 'disabled' });
  const headers = { Origin: origin, Authorization: `Bearer ${token}` };
  let probe;
  const probePath = path.join(output, 'file-probe.json');
  if (mode === 'prepare') {
    const content = `Full.NET deployment persistence probe ${new Date().toISOString()}`;
    const uploaded = await context.request.post(origin + '/api/v1/files/host-files', { headers,
      multipart: { file: { name: 'deployment-persistence-probe.txt', mimeType: 'text/plain', buffer: Buffer.from(content) } } });
    if (uploaded.status() !== 201) throw new Error(`上传失败：${uploaded.status()} ${(await uploaded.json()).code}`);
    probe = { id: (await uploaded.json()).id, content };
    await writeFile(probePath, JSON.stringify(probe));
  } else probe = JSON.parse(await readFile(probePath, 'utf8'));
  if (mode === 'rolling') {
    execFileSync('ssh.exe', [ssh, 'set -e; sudo k3s kubectl rollout restart deployment/fullnet-api-fullnet-api deployment/fullnet-worker-fullnet-worker -n fullnet-production; sudo k3s kubectl rollout status deployment/fullnet-worker-fullnet-worker -n fullnet-production --timeout=240s; sudo k3s kubectl rollout status deployment/fullnet-api-fullnet-api -n fullnet-production --timeout=240s; sudo python3 /usr/local/lib/fullnet/Refresh-Edge.py'], { timeout: 300000 });
    const existingSession = await context.request.get(origin + '/api/v1/me', { headers });
    assert.equal(existingSession.status(), 200, '滚动重启后原 Access Token/会话失效');
    const csrf = (await context.cookies()).find(cookie => cookie.name === 'fullnet-csrf')?.value;
    const refreshed = await context.request.post(origin + '/api/v1/auth/refresh', { headers: { Origin: origin, 'X-CSRF-Token': decodeURIComponent(csrf) } });
    if (!refreshed.ok()) throw new Error(`滚动后会话刷新失败：${refreshed.status()}`);
    headers.Authorization = `Bearer ${(await refreshed.json()).accessToken}`;
  }
  const preview = await context.request.get(`${origin}/api/v1/files/host-files/${probe.id}/preview`, { headers });
  if (!preview.ok()) throw new Error(`下载失败：${preview.status()}`);
  assert.equal(await preview.text(), probe.content);
  const cookies = await context.cookies();
  assert.ok(cookies.filter(cookie => cookie.name.startsWith('fullnet-')).every(cookie => cookie.secure), '认证 Cookie 必须带 Secure');
  const negotiated = await context.request.post(origin + '/hubs/notifications/negotiate?negotiateVersion=1', { headers });
  assert.equal(negotiated.status(), 200, 'SignalR 协商失败');
  const negotiation = await negotiated.json();
  await new Promise((resolve, reject) => {
    const socket = new WebSocket(`wss://${host}/hubs/notifications?id=${encodeURIComponent(negotiation.connectionToken)}&access_token=${encodeURIComponent(headers.Authorization.slice(7))}`);
    const timeout = setTimeout(() => { socket.close(); reject(new Error('SignalR JSON 握手超时')); }, 15000);
    socket.onopen = () => socket.send('{"protocol":"json","version":1}\u001e');
    socket.onmessage = event => {
      if (String(event.data).includes('{}\u001e')) { clearTimeout(timeout); socket.close(); resolve(); }
    };
    socket.onerror = () => { clearTimeout(timeout); reject(new Error('SignalR WebSocket 连接失败')); };
  });
  await page.setViewportSize({ width: 390, height: 844 });
  // 等待响应式状态与 CSS 过渡完成，不能把抽屉动画中间帧当作最终布局。
  await page.waitForTimeout(500);
  await page.screenshot({ path: path.join(output, 'mobile.png'), fullPage: true, animations: 'disabled' });
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth > innerWidth + 2);
  assert.equal(overflow, false, '移动视口存在横向溢出');
  assert.deepEqual(failures, [], '页面出现未处理异常');
  await writeFile(path.join(output, `result-${mode}.json`), JSON.stringify({ httpsCaAndIp: true, browser: 'Microsoft Edge',
    browserCertificatePolicy: '仅本服务已校验指纹例外，正式客户端须导入私有 CA', desktop: '1440x900', mobile: '390x844',
    protectedEndpointRejectsAnonymous: true, apiLogin: true, browserLoginAndNavigation: true, fileRoundTrip: true,
    fileId: probe.id, signalRJsonHandshake: true, secureCookies: true, rollingRestartPreservesSession: mode === 'rolling', horizontalOverflow: false, pageErrors: failures }, null, 2));
  console.log('HTTPS CA/IP、匿名拒绝、API/UI 登录与导航、S3 文件读写、桌面/移动布局检查通过。');
} finally {
  await context.close();
  await browser.close();
}
