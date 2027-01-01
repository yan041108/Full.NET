import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createPinia, setActivePinia } from 'pinia';
import { configureAuthentication, request } from '../api/http';
import { readAdminBrowserCsrfToken } from './oidc-center-login';
import { useSessionStore } from './session';
import { browserFixture, csrf, tenantId, userSessionId } from '../../test-support/browser-session-fixture';
vi.mock('../config/identity-auth', () => ({ adminIdentityAuthMode: 'oidc-center', resolveAdminOidcClientId: () => 'fullnet-admin-bff' }));
beforeEach(() => { setActivePinia(createPinia()); sessionStorage.clear(); });
afterEach(() => { configureAuthentication(); vi.unstubAllGlobals(); vi.restoreAllMocks(); });
describe('BFF session restoration', () => {
 it('票据读取失败直接进入重新连接，不刷新页面、不重放业务写入', async () => {
  const fetch = browserFixture(url => url === '/protected'
    ? Response.json({ status: 503, code: 'identity.browser.session_unavailable' }, { status: 503 }) : undefined);
  const session = useSessionStore();
  expect(await session.restore()).toBe(true);
  await expect(request('/protected', { method: 'POST' })).rejects.toMatchObject({ status: 503 });
  expect(session.state).toBe('unavailable');
  expect(session.currentUser).toBeUndefined();
  expect(session.navigation).toEqual([]);
  expect(session.availableTenants).toEqual([]);
  expect(readAdminBrowserCsrfToken()).toBeUndefined();
  expect(fetch.mock.calls.filter(([url]) => String(url).endsWith('/browser/session'))).toHaveLength(1);
  expect(await session.restore()).toBe(true);
  expect(session.currentUser?.sessionId).toBe(userSessionId);
  expect(readAdminBrowserCsrfToken()).toBe(csrf);
  expect(fetch.mock.calls.filter(([url]) => url === '/protected')).toHaveLength(1);
 });
 it('BFF 暂时不可用时清空旧防伪材料，恢复后从服务端重建权限', async () => {
  let outage = false;
  const fetch = browserFixture(url => {
   if (url.endsWith('/protected')) return new Response(null, { status: 401 });
   if (outage && url.endsWith('/browser/session')) return new Response(null, { status: 503 });
  });
  const session = useSessionStore();
  expect(await session.restore()).toBe(true);
  outage = true;
  await expect(request('/protected', { method: 'POST' })).rejects.toMatchObject({ status: 401 });
  expect(session.state).toBe('unavailable');
  expect(readAdminBrowserCsrfToken()).toBeUndefined();
  expect(session.can('tenancy.tenants.read')).toBe(false);
  outage = false;
  expect(await session.restore()).toBe(true);
  expect(session.can('tenancy.tenants.read')).toBe(true);
  expect(readAdminBrowserCsrfToken()).toBe(csrf);
  expect(fetch.mock.calls.filter(([url]) => url === '/protected')).toHaveLength(1);
 });
 it('restores with Cookie and exposes no OAuth credentials', async () => {
  const fetch = browserFixture(); const session = useSessionStore(); await session.restore();
  expect(session.state).toBe('authenticated'); expect(session.readAccessToken()).toBeUndefined();
  for (const [, init] of fetch.mock.calls) { expect(new Headers(init?.headers).has('authorization')).toBe(false); expect(init?.credentials).toBe('include'); }
  expect(sessionStorage.getItem('fullnet.admin.oidc.refresh')).toBeNull();
 });
 it('serializes concurrent restoration without token exchanges in the browser', async () => {
  let active = 0, maximum = 0;
  const fetch = browserFixture(async url => { if (!url.endsWith('/browser/session')) return undefined;
   maximum = Math.max(maximum, ++active); await new Promise(resolve => setTimeout(resolve, 10)); active--;
   return new Response(JSON.stringify({ csrfToken: csrf, expiresAtUtc: '2030-01-01T00:00:00Z' }));
  });
  const session = useSessionStore(); await Promise.all([session.restore(), session.restore()]);
  expect(session.state).toBe('authenticated'); expect(maximum).toBe(1);
  expect(fetch.mock.calls.some(([url]) => String(url).includes('/connect/token'))).toBe(false);
 });
 it('clears local state when the authority rejects a browser ticket', async () => {
  browserFixture(url => url.endsWith('/browser/session') ? new Response('{}', { status: 401 }) : undefined);
  const session = useSessionStore(); await session.restore(); expect(session.state).toBe('anonymous');
 });
});
