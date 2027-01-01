import { describe, expect, it, vi } from 'vitest';
import type { AuthenticationBridge, ConfigurableHttpClient, HttpRequestOptions } from '../src/api/http';
import { createH5IdentitySession } from '../src/features/identity/h5-identity-session';
import { createMpWeixinIdentitySession } from '../src/features/identity/mp-weixin-identity-session';
import { canChooseTenant } from '../src/features/identity/tenant-entry';

const tenant = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf297', identifier: 'acme', name: '示例组织', domain: 'acme.example' };
const host = {
  id: '019bc2b1-2a40-7cc3-8992-a80de51bf296', username: 'owner', displayName: '成员',
  tenantId: null, actorScope: 'host', scope: 'host', isSuperAdministrator: false,
  permissions: ['tenancy.tenants.read', 'tenancy.tenants.switch'],
  sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf298', preferredLocale: 'zh-CN' as const,
  profileVersion: 1, passwordChangeRequired: false
};
const token = { tokenType: 'Bearer', accessToken: 'host-token', expiresAtUtc: '2099-01-01T00:00:00Z' };
const context = { tenantId: tenant.id, identifier: tenant.identifier, name: tenant.name, scope: 'tenant:' + tenant.id.replaceAll('-', '') };
const switched = { ...token, accessToken: 'scoped-token', context };
const member = { ...host, scope: context.scope, tenantId: tenant.id, permissions: ['points.wallets.read'] };

function setup(platform: 'h5' | 'weixin', ...responses: unknown[]) {
  const queue = [token, host, ...responses];
  const calls: Array<[HttpRequestOptions, string | undefined]> = [];
  let bridge: AuthenticationBridge | undefined;
  const http: ConfigurableHttpClient = {
    configureAuthentication(value) { bridge = value; },
    async upload() { throw new Error('unexpected'); },
    async request<T>(options: HttpRequestOptions): Promise<T> {
      calls.push([options, bridge?.getAccessToken(options.path)]);
      const value = await queue.shift();
      if (value instanceof Error) throw value;
      return value as T;
    }
  };
  const session = platform === 'h5' ? createH5IdentitySession({ http, readCsrfHeaders: () => ({}) })
    : createMpWeixinIdentitySession({ http });
  return { session, calls, walletToken: () => bridge?.getAccessToken('/api/v1/points/me/accounts') };
}

it('仅已认证的 Host 本人同时拥有两个权限时进入选择页', () => {
  expect(canChooseTenant({ state: 'authenticated', currentUser: host })).toBe(true);
  for (const change of [{ tenantId: tenant.id }, { actorScope: 'tenant' }, { passwordChangeRequired: true },
    { permissions: ['tenancy.tenants.switch'] }, { permissions: ['tenancy.tenants.read'] }])
    expect(canChooseTenant({ state: 'authenticated', currentUser: { ...host, ...change } })).toBe(false);
});

for (const platform of ['h5', 'weixin'] as const) {
  describe(platform, () => {
    it('只允许从当前目录选择，切换后重新核实本人并替换权限', async () => {
      const { session, calls } = setup(platform, [tenant], switched, member);
      await session.login('owner', 'secret');
      await expect(session.enterTenant(tenant.id)).rejects.toThrow();
      expect(await session.listAvailableTenants()).toEqual([tenant]);
      await expect(session.enterTenant(host.id)).rejects.toThrow();
      const operation = session.enterTenant(tenant.id);
      expect(session.snapshot()).toEqual({ state: 'initializing' });
      expect(session.readAccessToken()).toBeUndefined();
      await expect(session.enterTenant(tenant.id)).rejects.toThrow();
      await operation;
      expect(calls.slice(2)).toEqual([
        [{ path: '/api/v1/tenancy/available', retryUnauthorized: false }, 'host-token'],
        [{ path: '/api/v1/tenancy/context', method: 'PUT', data: { tenantId: tenant.id }, retryUnauthorized: false }, 'host-token'],
        [{ path: '/api/v1/me', retryUnauthorized: false }, 'scoped-token']
      ]);
      expect(session.can('tenancy.tenants.switch')).toBe(false);
      expect(session.can('points.wallets.read')).toBe(true);
      expect(session.snapshot().currentUser).toEqual(member);
      await expect(session.listAvailableTenants()).rejects.toThrow();
    });

    it('重复目录、不同租户、不同用户或会话、失败响应均不能继续', async () => {
      const invalid = setup(platform, [tenant, tenant]);
      await invalid.session.login('owner', 'secret');
      await expect(invalid.session.listAvailableTenants()).rejects.toThrow();
      for (const [change, me] of [
        [{ ...switched, context: { ...context, identifier: 'another' } }, member],
        [new Error('offline'), member], [switched, { ...member, tenantId: host.id }],
        [switched, { ...member, scope: 'host' }], [switched, { ...member, id: tenant.id }],
        [switched, { ...member, sessionId: host.id }], [switched, { ...member, passwordChangeRequired: true }]
      ]) {
        const { session } = setup(platform, [tenant], change, me);
        await session.login('owner', 'secret');
        await session.listAvailableTenants();
        await expect(session.enterTenant(tenant.id)).rejects.toThrow();
        expect(session.snapshot()).toEqual({ state: 'anonymous' });
        expect(session.readAccessToken()).toBeUndefined();
      }
    });

    it('切换期间注销，迟到的用户资料不能重新建立会话', async () => {
      let resolve!: (value: unknown) => void;
      const later = new Promise(done => { resolve = done; });
      const { session, calls, walletToken } = setup(platform, [tenant], switched, later);
      await session.login('owner', 'secret');
      await session.listAvailableTenants();
      const operation = session.enterTenant(tenant.id);
      await vi.waitFor(() => expect(calls).toHaveLength(5));
      expect(walletToken()).toBeUndefined();
      await session.logout();
      resolve(member);
      await expect(operation).rejects.toThrow();
      expect(session.snapshot()).toEqual({ state: 'anonymous' });
      expect(session.readAccessToken()).toBeUndefined();
    });
  });
}
