import {
  isCurrentUserResponse,
  isTokenResponse,
  type CurrentUserResponse,
  type TokenResponse
} from '@fullnet/client-contracts';

import type { ConfigurableHttpClient } from '../../api/http';
import { createTenantEntry } from './tenant-entry';

import type {
  IdentitySessionController as H5IdentitySessionController,
  IdentitySessionSnapshot as H5IdentitySessionSnapshot,
  IdentitySessionState as H5IdentitySessionState
} from './identity-session-types';

export type { H5IdentitySessionController, H5IdentitySessionSnapshot, H5IdentitySessionState };

export interface H5IdentitySessionOptions {
  readonly http: ConfigurableHttpClient;
  readonly readCsrfHeaders: () => Readonly<Record<string, string>>;
}

/**
 * 创建 H5 专用身份会话。访问令牌只存在闭包内，刷新令牌仍由浏览器 HttpOnly Cookie 承载。
 */
export function createH5IdentitySession(
  options: H5IdentitySessionOptions
): H5IdentitySessionController {
  const { http, readCsrfHeaders } = options;
  let state: H5IdentitySessionState = 'initializing';
  let token: TokenResponse | undefined;
  let currentUser: CurrentUserResponse | undefined;
  let generation = 0;
  let restoreInFlight: Promise<boolean> | undefined;
  let changingTenant: number | undefined;
  const listeners = new Set<(snapshot: H5IdentitySessionSnapshot) => void>();

  http.configureAuthentication({
    getGeneration: () => generation,
    getAccessToken: path => changingTenant !== generation || path === '/api/v1/tenancy/context' || path === '/api/v1/me'
      ? token?.accessToken : undefined,
    refresh: () => changingTenant === generation ? Promise.resolve(false) : refreshAccessToken()
  });

  async function login(username: string, password: string): Promise<void> {
    const operationGeneration = ++generation;
    try {
      const value = await http.request<unknown>({
        path: '/api/v1/auth/login',
        method: 'POST',
        data: { username, password },
        retryUnauthorized: false
      });
      if (!isTokenResponse(value)) {
        throw new TypeError('登录响应不符合 TokenResponse 契约。');
      }

      if (operationGeneration !== generation) {
        return;
      }

      token = value;
      const profile = await loadCurrentUser(operationGeneration);
      if (operationGeneration !== generation) {
        return;
      }

      currentUser = profile;
      state = 'authenticated';
      notify();
    } catch (error: unknown) {
      if (operationGeneration === generation) {
        clearLocal();
      }
      throw error;
    }
  }

  function restore(): Promise<boolean> {
    if (changingTenant === generation) return Promise.resolve(false);
    if (restoreInFlight !== undefined) {
      return restoreInFlight;
    }

    const pending = performRestore().finally(() => {
      if (restoreInFlight === pending) {
        restoreInFlight = undefined;
      }
    });
    restoreInFlight = pending;
    return pending;
  }

  async function performRestore(): Promise<boolean> {
    const operationGeneration = ++generation;
    state = 'initializing';
    notify();
    if (!await refreshAccessToken(operationGeneration)) {
      return false;
    }

    try {
      const profile = await loadCurrentUser(operationGeneration);
      if (operationGeneration !== generation) {
        return false;
      }

      currentUser = profile;
      state = 'authenticated';
      notify();
      return true;
    } catch {
      if (operationGeneration === generation) {
        clearLocal();
      }
      return false;
    }
  }

  async function refreshAccessToken(operationGeneration = generation): Promise<boolean> {
    try {
      const value = await http.request<unknown>({
        path: '/api/v1/auth/refresh',
        method: 'POST',
        headers: readCsrfHeaders(),
        retryUnauthorized: false
      });
      if (!isTokenResponse(value) || operationGeneration !== generation) {
        if (operationGeneration === generation) {
          clearLocal();
        }
        return false;
      }

      token = value;
      return true;
    } catch {
      if (operationGeneration === generation) {
        clearLocal();
      }
      return false;
    }
  }

  async function loadCurrentUser(operationGeneration: number): Promise<CurrentUserResponse> {
    const value = await http.request<unknown>({ path: '/api/v1/me' });
    if (!isCurrentUserResponse(value) || operationGeneration !== generation) {
      throw new TypeError('当前用户响应不符合 CurrentUserResponse 契约。');
    }
    return value;
  }

  async function logout(): Promise<void> {
    clearLocal();
    await http.request<void>({
      path: '/api/v1/auth/logout',
      method: 'POST',
      headers: readCsrfHeaders(),
      retryUnauthorized: false
    });
  }

  const tenantEntry = createTenantEntry(http, snapshot, () => {
    const version = ++generation;
    changingTenant = version;
    restoreInFlight = undefined;
    state = 'initializing';
    currentUser = undefined;
    notify();
    return {
      stage(next) {
        if (generation !== version) return false;
        token = next;
        return true;
      },
      commit(next) {
        if (generation !== version) return false;
        changingTenant = undefined;
        generation++;
        currentUser = next;
        state = 'authenticated';
        notify();
        return true;
      },
      abort() {
        if (generation === version) clearLocal();
      }
    };
  });

  function can(permission: string): boolean {
    return state === 'authenticated'
      && currentUser?.permissions.includes(permission) === true;
  }

  function readAccessToken(): string | undefined {
    return changingTenant === generation ? undefined : token?.accessToken;
  }

  function snapshot(): H5IdentitySessionSnapshot {
    return currentUser === undefined
      ? { state }
      : { state, currentUser };
  }

  function subscribe(listener: (snapshot: H5IdentitySessionSnapshot) => void): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
  }

  function notify(): void {
    const nextSnapshot = snapshot();
    for (const listener of listeners) {
      listener(nextSnapshot);
    }
  }

  function clearLocal(): void {
    generation++;
    tenantEntry.clearChoices();
    changingTenant = undefined;
    token = undefined;
    currentUser = undefined;
    state = 'anonymous';
    notify();
  }

  function dispose(): void {
    restoreInFlight = undefined;
    clearLocal();
    listeners.clear();
    http.configureAuthentication();
  }

  return {
    listAvailableTenants: tenantEntry.listAvailableTenants,
    enterTenant: tenantEntry.enterTenant,
    login,
    restore,
    logout,
    can,
    readAccessToken,
    snapshot,
    subscribe,
    dispose
  };
}
