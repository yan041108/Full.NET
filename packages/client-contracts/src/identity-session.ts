import { readCsrfHeaders } from './csrf.js';
import { changePassword as changePasswordRequest } from './change-password.js';
import { FullNetNetworkError, type HttpClient } from './http.js';
import type { SessionRefreshCoordinator } from './session-refresh-coordinator.js';
import {
  isCurrentUserResponse,
  isLocalePreferenceResponse,
  isTokenResponse,
  type CurrentUserResponse,
  type SupportedLocale,
  type TokenResponse
} from './identity.js';
import { isNavigationTree } from './authorization.js';
import type { NavigationNode } from './authorization.js';
import {
  isTenantContextSummaryArray,
  isTenantContextTokenResponse,
  type TenantContextSummary
} from './tenancy.js';
import { isFullNetProblemDetails } from './problem-details.js';
import {
  identityGetCurrentUser,
  identityLogin,
  identityLogout,
  identityRefreshSession,
  identityUpdatePreferredLocale
} from './generated/startup-operations.generated.js';

export type SessionState = 'initializing' | 'authenticated' | 'anonymous' | 'unavailable';

/** 无法验证时关闭权限，仅允许重新从服务端恢复。凭据被拒绝或响应不合约时回到登录。 */
function recoveryFailureState(error: unknown): 'unavailable' | 'anonymous' {
  return error instanceof FullNetNetworkError
    || (isFullNetProblemDetails(error) && [500, 502, 503, 504].includes(error.status))
    ? 'unavailable' : 'anonymous';
}

// 三个 Cookie 控制请求共享协议选项；调用时复制，避免自定义传输修改共享对象。
const cookieSessionRequestOptions = { retryUnauthorized: false, skipAuthentication: true };

export interface IdentitySessionSnapshot {
  state: SessionState;
  currentUser?: CurrentUserResponse;
  navigation: NavigationNode[];
  availableTenants: TenantContextSummary[];
  switching: boolean;
  savingLocale: boolean;
  currentContextName: string;
}

export interface IdentitySessionController {
  /** 可取消本次认证；取消只阻断本地接入，不承诺撤销服务端已经写入的 Cookie。 */
  login(username: string, password: string, signal?: AbortSignal): Promise<void>;
  /** 使用 OIDC 授权码流程已兑换的访问令牌建立本地会话。 */
  completeOidcAuthorization(accessTokenResponse: TokenResponse, signal?: AbortSignal): Promise<void>;
  restore(): Promise<boolean>;
  reloadAuthenticatedContext(): Promise<void>;
  switchTenant(tenantId: string | null): Promise<void>;
  changeLocale(locale: SupportedLocale): Promise<void>;
  /** 仅在本次改密及会话快照仍有效时确认成功，取消或上下文刷新失败返回 false。 */
  changePassword(currentPassword: string, newPassword: string): Promise<boolean>;
  logout(): Promise<void>;
  /** 在服务端已撤销会话时仅清理本地凭据，不再调用 Logout 端点。 */
  invalidateLocalSession(): void;
  can(permission: string): boolean;
  readAccessToken(): string | undefined;
  /** 复用 HTTP 会话的续签与跨标签协调，供长连接在令牌到期前调用。 */
  refreshAccessToken(): Promise<boolean>;
  snapshot(): IdentitySessionSnapshot;
  subscribe(listener: (snapshot: IdentitySessionSnapshot) => void): () => void;
  dispose(): void;
}

export interface IdentitySessionOptions {
  http: HttpClient;
  i18n: {
    getLocale: () => SupportedLocale;
    setLocale: (locale: SupportedLocale) => void;
  };
  isSupportedNavigationTree: (navigation: readonly NavigationNode[]) => boolean;
  sessionRefreshCoordinator?: SessionRefreshCoordinator;
  /** 浏览器 Cookie 会话不接收 TokenResponse；所有 OAuth 凭据由同源 BFF 保管。 */
  browserSession?: {
    restore(): Promise<boolean>;
    getCsrfToken(): string | undefined;
    switchTenant(tenantId: string | null): Promise<void>;
    changePassword(currentPassword: string, newPassword: string): Promise<void>;
    logout(): Promise<void>;
    clear(): void;
  };
  /** 替代默认 Cookie 刷新路径，供 OIDC 中心等外部令牌续签使用。 */
  externalRefreshAccessToken?: (
    operationGeneration: number
  ) => Promise<TokenResponse | null | undefined>;
  /** 上下文切换成功后处理可选 refresh token 轮换（OIDC 中心模式）。 */
  onTenantContextTokenResponse?: (
    response: import('./tenancy.js').TenantContextTokenResponse
  ) => void;
}

const readTenantsPermission = 'tenancy.tenants.read';
const contextConflictCode = 'identity.session_context_conflict';

/**
 * 创建无框架身份会话状态机；Access Token 只保存在闭包内，不写入浏览器持久化存储。
 */
export function createIdentitySession(
  options: IdentitySessionOptions
): IdentitySessionController {
  const {
    http,
    i18n,
    isSupportedNavigationTree,
    sessionRefreshCoordinator,
    browserSession,
    externalRefreshAccessToken,
    onTenantContextTokenResponse
  } = options;
  let state: SessionState = 'initializing';
  let currentUser: CurrentUserResponse | undefined;
  let navigation: NavigationNode[] = [];
  let availableTenants: TenantContextSummary[] = [];
  let switching = false;
  let savingLocale = false;
  let token: TokenResponse | undefined;
  let passwordCsrf: string | null = null;
  let sessionGeneration = 0;
  let restoreOperation: { generation: number; promise: Promise<boolean> } | undefined;
  const listeners = new Set<(snapshot: IdentitySessionSnapshot) => void>();
  const unsubscribeCoordinator = sessionRefreshCoordinator?.subscribe(message => {
    if (message.sourceId === sessionRefreshCoordinator.tabId) {
      return;
    }

    if (message.type === 'session-cleared') {
      clearLocal();
      return;
    }

    if (browserSession || externalRefreshAccessToken || state !== 'authenticated' || switching) return;

    if (message.type === 'password-session-rotated' && token
      && passwordCsrf === message.previousCsrf
      && readPasswordCsrf() === message.currentCsrf) {
      // 只接收同一浏览器 Cookie 代次的交接。上下文与权限重新从服务端读取。
      passwordCsrf = message.currentCsrf;
      token = message.token;
      const generation = ++sessionGeneration;
      state = 'initializing';
      notify();
      void restoreAuthenticatedSnapshot(generation);
    }

  });

  http.configureAuthentication({
    getSessionGeneration: () => sessionGeneration,
    getAccessToken: () => token?.accessToken,
    getCsrfToken: () => browserSession?.getCsrfToken(),
    onBrowserSessionUnavailable: browserSession ? () => {
      if (state === 'authenticated') clearLocal('unavailable');
    } : undefined,
    refresh: () => state === 'unavailable' || state === 'anonymous'
      ? Promise.resolve(false) : refreshAccessToken()
  });
  http.configureRequestLocale(() => i18n.getLocale());

  async function login(username: string, password: string, signal?: AbortSignal): Promise<void> {
    if (browserSession) throw new Error('identity.browser_interactive_login_required');
    await establishAuthentication(() => identityLogin(http,
      { body: { username, password } }, signal, { ...cookieSessionRequestOptions, retryUnauthorized: false }), signal, true);
  }

  async function completeOidcAuthorization(
    accessTokenResponse: TokenResponse,
    signal?: AbortSignal
  ): Promise<void> {
    if (browserSession) throw new Error('identity.browser_interactive_login_required');
    await establishAuthentication(async () => accessTokenResponse, signal);
  }

  /** 认证取消只能清理所属代次，成功通知前解除监听，避免路由卸载撤销刚建立的会话。 */
  async function establishAuthentication(loadToken: () => Promise<unknown>, signal?: AbortSignal, passwordLogin = false): Promise<void> {
    signal?.throwIfAborted();
    const operationGeneration = ++sessionGeneration;
    const abort = (): void => { if (operationGeneration === sessionGeneration) clearLocal(); };
    signal?.addEventListener('abort', abort, { once: true });
    try {
      const value = await loadToken();
      if (signal?.aborted || operationGeneration !== sessionGeneration) return;
      // 生成守卫不强制 Bearer / 非空 expires；会话层保留更严格的手写契约。
      if (!isTokenResponse(value)) throw new TypeError('认证响应不符合 TokenResponse 契约。');
      token = value;
      passwordCsrf = passwordLogin ? readPasswordCsrf() : null;
      if (!await loadAuthenticatedSnapshot(operationGeneration, signal)) {
        return;
      }
      // 快照返回与当前 continuation 之间也可发生取消或新认证，提交前必须再次核对。
      if (signal?.aborted || operationGeneration !== sessionGeneration) return;
      signal?.removeEventListener('abort', abort);
      state = 'authenticated';
      notify();
    } catch (error: unknown) {
      if (signal?.aborted || operationGeneration !== sessionGeneration) {
        return;
      }
      clear();
      throw error;
    } finally {
      signal?.removeEventListener('abort', abort);
    }
  }

  function restore(): Promise<boolean> {
    return restoreSession();
  }

  /** 同一认证代次共用恢复任务；先登记再通知，防止订阅者重入产生重复刷新。 */
  function restoreSession(): Promise<boolean> {
    const operationGeneration = sessionGeneration;
    if (restoreOperation?.generation === operationGeneration) return restoreOperation.promise;
    const operation = {
      generation: operationGeneration,
      promise: Promise.resolve().then(() => restoreSnapshot(operationGeneration))
    };
    restoreOperation = operation;
    const release = (): void => { if (restoreOperation === operation) restoreOperation = undefined; };
    void operation.promise.then(release, release);
    state = 'initializing';
    notify();
    return operation.promise;
  }

  async function restoreSnapshot(operationGeneration: number): Promise<boolean> {
    if (!await refreshAccessToken(operationGeneration)) {
      return false;
    }

    return restoreAuthenticatedSnapshot(operationGeneration);
  }

  async function restoreAuthenticatedSnapshot(operationGeneration: number): Promise<boolean> {
    try {
      if (!await loadAuthenticatedSnapshot(operationGeneration)) {
        return false;
      }
      if (operationGeneration !== sessionGeneration) return false;
      state = 'authenticated';
      notify();
      return true;
    } catch (error) {
      if (operationGeneration === sessionGeneration) {
        clearLocal(recoveryFailureState(error));
      }

      return false;
    }
  }

  async function reloadAuthenticatedContext(): Promise<void> {
    if (state !== 'authenticated' || (token === undefined && browserSession === undefined)) {
      return;
    }

    const operationGeneration = sessionGeneration;
    try {
      if (!await loadAuthenticatedSnapshot(operationGeneration)) {
        return;
      }

      notify();
    } catch (error) {
      if (operationGeneration === sessionGeneration) {
        clearLocal(recoveryFailureState(error));
      }
    }
  }

  function readPasswordCsrf(): string | null {
    return new Headers(readCsrfHeaders()).get('X-CSRF-Token');
  }

  async function refreshAccessToken(operationGeneration = sessionGeneration): Promise<boolean> {
    const initialToken = token;
    const execute = async (): Promise<boolean> => {
      // 等待跨标签锁期间可能已经注销或新登录，旧任务不得再外发 Cookie 刷新。
      if (operationGeneration !== sessionGeneration) return false;
      if (token && token !== initialToken) return true;
      const tokenBeforeRefresh = token;
      try {
        if (browserSession) {
          const valid = await browserSession.restore();
          if (operationGeneration !== sessionGeneration) return false;
          if (!valid) clearLocal();
          return valid;
        }
        if (externalRefreshAccessToken !== undefined) {
          const value = await externalRefreshAccessToken(operationGeneration);
          if (operationGeneration !== sessionGeneration) {
            return false;
          }

          if (!isTokenResponse(value)) {
            if (token === tokenBeforeRefresh) {
              clearLocal();
            }

            return false;
          }

          token = value;
          return true;
        }

        const previousCsrf = readPasswordCsrf();
        // 缺少有效的防伪 Cookie 时无法恢复密码会话，直接结束匿名启动。
        if (!previousCsrf) {
          clearLocal();
          return false;
        }

        const value = await identityRefreshSession(
          http,
          {},
          undefined,
          {
            // Cookie 刷新独立于已失效的租户访问令牌，避免被带入租户 SQL 上下文。
            ...cookieSessionRequestOptions,
            headers: { 'X-CSRF-Token': previousCsrf }
          }
        );
        if (operationGeneration !== sessionGeneration) {
          return false;
        }

        if (!isTokenResponse(value)) {
          if (token === tokenBeforeRefresh) {
            clearLocal();
          }

          return false;
        }

        token = value;
        passwordCsrf = readPasswordCsrf();
        if (passwordCsrf && passwordCsrf !== previousCsrf) {
          sessionRefreshCoordinator?.notifyPasswordSessionRotated?.(previousCsrf, passwordCsrf, value);
        }
        return true;
      } catch (error) {
        // 租户切换会轮换刷新 Cookie；在途 401 的 Refresh 失败不得覆盖已经成功签发的新 Access Token。
        if (operationGeneration === sessionGeneration && token === tokenBeforeRefresh) {
          clearLocal(recoveryFailureState(error));
        }

        return false;
      }
    };

    if (sessionRefreshCoordinator === undefined) {
      return execute();
    }

    return sessionRefreshCoordinator.runExclusive(execute, { broadcastCompletion: false });
  }

  async function switchTenant(tenantId: string | null): Promise<void> {
    if (switching) {
      return;
    }

    const operationGeneration = sessionGeneration;
    switching = true;
    notify();
    try {
      try {
        await changeTenantContext(tenantId, operationGeneration);
      } catch (error: unknown) {
        if (operationGeneration !== sessionGeneration) {
          return;
        }

        if (!isFullNetProblemDetails(error)
          || error.code !== contextConflictCode
          || !await refreshAccessToken(operationGeneration)) {
          throw error;
        }

        // 并发冲突只使用最新刷新会话重试一次，防止循环覆盖服务端较新的上下文。
        try {
          await changeTenantContext(tenantId, operationGeneration);
        } catch (retryError: unknown) {
          if (operationGeneration !== sessionGeneration) {
            return;
          }

          // Refresh 已替换 Token；重试失败时必须清空旧快照，避免授权范围错配。
          clear();
          throw retryError;
        }
      }
    } finally {
      switching = false;
      notify();
    }
  }

  async function changeLocale(locale: SupportedLocale): Promise<void> {
    if (state !== 'authenticated' || currentUser === undefined) {
      i18n.setLocale(locale);
      return;
    }

    if (savingLocale) {
      return;
    }

    const operationGeneration = sessionGeneration;
    const profileVersion = currentUser.profileVersion;
    savingLocale = true;
    notify();
    try {
      const value = await identityUpdatePreferredLocale(http, {
        body: { locale, profileVersion }
      });
      // 生成守卫只校验 string/number；会话层要求 SupportedLocale 与正整数版本。
      if (!isLocalePreferenceResponse(value)) {
        throw new TypeError('语言偏好响应不符合契约。');
      }

      if (operationGeneration !== sessionGeneration || currentUser === undefined) {
        return;
      }

      // 保留可能并发更新的租户上下文，只提交服务端确认的资料偏好字段。
      currentUser = {
        ...currentUser,
        preferredLocale: value.preferredLocale,
        profileVersion: value.profileVersion
      };
      i18n.setLocale(value.preferredLocale);
    } finally {
      savingLocale = false;
      notify();
    }
  }

  async function changePassword(
    currentPassword: string,
    newPassword: string
  ): Promise<boolean> {
    if (state !== 'authenticated' || currentUser === undefined) {
      throw new Error('identity.session_not_authenticated');
    }

    const operationGeneration = sessionGeneration;
    if (browserSession) {
      await browserSession.changePassword(currentPassword, newPassword);
      if (operationGeneration !== sessionGeneration) return false;
      clearLocal();
      return true;
    }
    const userId = currentUser.id;
    const value = await changePasswordRequest(
      http,
      currentPassword,
      newPassword
    );
    if (operationGeneration !== sessionGeneration) {
      return false;
    }

    token = value;
    await reloadAuthenticatedContext();
    return operationGeneration === sessionGeneration
      && state === 'authenticated' && currentUser?.id === userId;
  }

  async function changeTenantContext(
    tenantId: string | null,
    operationGeneration: number
  ): Promise<void> {
    if (browserSession) {
      try {
        await browserSession.switchTenant(tenantId);
        if (operationGeneration !== sessionGeneration) return;
        if (!await loadAuthenticatedSnapshot(operationGeneration)) return;
        state = 'authenticated'; notify(); return;
      } catch (error) {
        if (operationGeneration === sessionGeneration
          && !(isFullNetProblemDetails(error) && error.code === contextConflictCode)) clearLocal();
        throw error;
      }
    }
    const value = await http.request<unknown>('/api/v1/tenancy/context', {
      method: 'PUT',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ tenantId })
    });
    if (!isTenantContextTokenResponse(value)) {
      throw new TypeError('租户上下文响应不符合契约。');
    }

    if (operationGeneration !== sessionGeneration) {
      return;
    }

    token = value;
    onTenantContextTokenResponse?.(value);
    try {
      if (!await loadAuthenticatedSnapshot(operationGeneration)) {
        return;
      }
      if (operationGeneration !== sessionGeneration) return;
      state = 'authenticated';
      notify();
    } catch (error: unknown) {
      if (operationGeneration !== sessionGeneration) {
        return;
      }

      // 服务端上下文已切换时，不得继续使用旧授权快照；失败关闭可阻断跨上下文误授权。
      clear();
      throw error;
    }
  }

  async function logout(): Promise<void> {
    if (browserSession) {
      // 防伪材料在请求发出后清理；先推进代际，阻止在途响应恢复本地身份。
      sessionGeneration++;
      try { await browserSession.logout(); }
      finally { clearLocal(); sessionRefreshCoordinator?.notifySessionCleared(); }
      return;
    }
    const headers = readCsrfHeaders();
    // Logout 立即推进代际，避免在途 Refresh 或上下文切换重新写回旧令牌。
    clearLocal();
    sessionRefreshCoordinator?.notifySessionCleared();
    try {
      await identityLogout(
        http,
        {},
        undefined,
        {
          ...cookieSessionRequestOptions,
          headers
        }
      );
    } catch {
      // 本地清理不依赖网络成功，服务端仍由会话过期与重用检测兜底。
    }
  }

  function invalidateLocalSession(): void {
    clearLocal();
    sessionRefreshCoordinator?.notifySessionCleared();
  }

  async function loadAuthenticatedSnapshot(
    operationGeneration: number,
    signal?: AbortSignal
  ): Promise<boolean> {
    const userValue = await identityGetCurrentUser(http, {}, signal);
    // 生成守卫不校验 SupportedLocale 与 profileVersion>0；会话快照仍要求手写契约。
    if (!isCurrentUserResponse(userValue)) {
      throw new TypeError('当前用户响应不符合契约。');
    }

    if (operationGeneration !== sessionGeneration) {
      return false;
    }

    if (userValue.passwordChangeRequired) {
      currentUser = userValue;
      i18n.setLocale(userValue.preferredLocale);
      navigation = [];
      availableTenants = [];
      return true;
    }

    const navigationValue = await http.request<unknown>('/api/v1/navigation', {}, signal);
    if (!isNavigationTree(navigationValue)
      || !isSupportedNavigationTree(navigationValue)) {
      throw new TypeError('导航响应不符合本地组件白名单。');
    }

    let tenantValues: TenantContextSummary[] = [];
    if (userValue.permissions.includes(readTenantsPermission)) {
      const tenantValue = await http.request<unknown>('/api/v1/tenancy/available', {}, signal);
      if (!isTenantContextSummaryArray(tenantValue)) {
        throw new TypeError('可用租户响应不符合契约。');
      }

      tenantValues = tenantValue;
    }

    if (operationGeneration !== sessionGeneration) {
      return false;
    }

    // 所有不可信响应都通过守卫后再原子替换，避免新旧授权数据混杂。
    currentUser = userValue;
    navigation = navigationValue;
    availableTenants = tenantValues;
    i18n.setLocale(userValue.preferredLocale);
    return true;
  }

  function can(permission: string): boolean {
    return state === 'authenticated' && currentUser?.permissions.includes(permission) === true;
  }

  /**
   * 仅供认证传输适配器按需读取内存令牌；不得写入快照、DOM 或持久化存储。
   */
  function readAccessToken(): string | undefined {
    return token?.accessToken;
  }

  function clearLocal(nextState: 'anonymous' | 'unavailable' = 'anonymous'): void {
    sessionGeneration++;
    token = undefined;
    passwordCsrf = null;
    browserSession?.clear();
    currentUser = undefined;
    navigation = [];
    availableTenants = [];
    state = nextState;
    notify();
  }

  function clear(): void {
    clearLocal();
  }

  function buildSnapshot(): IdentitySessionSnapshot {
    const activeTenant = availableTenants.find(
      tenant => tenant.id === currentUser?.tenantId
    );
    return {
      state,
      currentUser,
      navigation,
      availableTenants,
      switching,
      savingLocale,
      currentContextName: activeTenant?.name ?? (
        currentUser?.tenantId ? currentUser.scope : 'Full.NET Host'
      )
    };
  }

  function snapshot(): IdentitySessionSnapshot {
    return buildSnapshot();
  }

  function subscribe(
    listener: (value: IdentitySessionSnapshot) => void
  ): () => void {
    listeners.add(listener);
    listener(buildSnapshot());
    return () => listeners.delete(listener);
  }

  function notify(): void {
    const value = buildSnapshot();
    listeners.forEach(listener => listener(value));
  }

  function dispose(): void {
    sessionGeneration++;
    listeners.clear();
    unsubscribeCoordinator?.();
    token = undefined;
    http.configureAuthentication();
    http.configureRequestLocale();
  }

  return {
    login,
    completeOidcAuthorization,
    restore,
    reloadAuthenticatedContext,
    switchTenant,
    changeLocale,
    changePassword,
    logout,
    invalidateLocalSession,
    can,
    readAccessToken,
    refreshAccessToken: () => state === 'authenticated' && !switching
      ? refreshAccessToken() : Promise.resolve(false),
    snapshot,
    subscribe,
    dispose
  };
}
