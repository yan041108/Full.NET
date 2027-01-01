import {
  isCurrentUserResponse,
  isTenantContextSummaryArray,
  isTenantContextTokenResponse,
  type CurrentUserResponse,
  type TenantContextSummary,
  type TokenResponse
} from '@fullnet/client-contracts';
import type { HttpClient } from '../../api/http';
import type { IdentitySessionSnapshot } from './identity-session-types';

interface Transition {
  stage(token: TokenResponse): boolean;
  commit(user: CurrentUserResponse): boolean;
  abort(): void;
}

/** 仅允许已登录的平台用户选择首次进入的租户。当前租户内的普通业务页面不能隐式切换上下文。 */
export function canChooseTenant(snapshot: IdentitySessionSnapshot): boolean {
  const user = snapshot.currentUser;
  return snapshot.state === 'authenticated' && user?.actorScope === 'host' && user.scope === 'host'
    && user.tenantId === null && !user.passwordChangeRequired
    && user.permissions.includes('tenancy.tenants.read') && user.permissions.includes('tenancy.tenants.switch');
}

/** 平台地址由部署配置确定。目录中的域名只用于展示，不能成为携带令牌的请求地址。 */
export function createTenantEntry(http: HttpClient, snapshot: () => IdentitySessionSnapshot, begin: () => Transition) {
  let owner: CurrentUserResponse | undefined;
  let choices = new Map<string, string>();
  let revision = 0;

  function host() {
    const session = snapshot();
    if (!canChooseTenant(session) || !session.currentUser) throw new Error('identity.tenant_unavailable');
    return session.currentUser;
  }

  function clearChoices() {
    revision++;
    owner = undefined;
    choices.clear();
  }

  async function listAvailableTenants(): Promise<TenantContextSummary[]> {
    const initial = host();
    clearChoices();
    const version = revision;
    const list = await http.request<unknown>({ path: '/api/v1/tenancy/available', retryUnauthorized: false });
    if (version !== revision || host() !== initial || !isTenantContextSummaryArray(list))
      throw new Error('identity.tenant_list_changed');
    owner = initial;
    choices = new Map(list.map(item => [item.id, item.identifier]));
    return list;
  }

  async function enterTenant(tenantId: string): Promise<void> {
    const initial = host();
    const identifier = choices.get(tenantId);
    if (owner !== initial || !identifier) throw new Error('identity.tenant_unavailable');
    clearChoices();
    const transition = begin();
    try {
      const result = await http.request<unknown>({
        path: '/api/v1/tenancy/context', method: 'PUT', data: { tenantId }, retryUnauthorized: false
      });
      if (!isTenantContextTokenResponse(result) || result.context.tenantId !== tenantId
        || result.context.identifier !== identifier || !transition.stage(result))
        throw new Error('identity.tenant_context_changed');

      // 使用新凭证回查本人和授权。只有完整身份匹配后才能对业务页面公开新权限。
      const user = await http.request<unknown>({ path: '/api/v1/me', retryUnauthorized: false });
      if (!isCurrentUserResponse(user) || user.id !== initial.id || user.sessionId !== initial.sessionId
        || user.tenantId !== tenantId || user.actorScope !== 'host' || user.scope !== result.context.scope
        || user.passwordChangeRequired || !transition.commit(user))
        throw new Error('identity.tenant_profile_changed');
    } catch (error) {
      // 服务端可能已提交切换，禁止恢复可能失效的旧平台令牌。
      transition.abort();
      throw error;
    }
  }

  return { listAvailableTenants, enterTenant, clearChoices };
}
