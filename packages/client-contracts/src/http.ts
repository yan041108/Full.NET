import { readProblemDetails } from './problem-details.js';

/** 请求尚未取得 HTTP 响应，供界面区分连接故障和服务端拒绝。 */
export class FullNetNetworkError extends TypeError {
  constructor() {
    super('The request did not receive an HTTP response.');
  }
}

export interface AuthenticationBridge {
  /** 会话清理或重新登录后，旧请求不得借用新身份刷新和重放。 */
  getSessionGeneration?: () => number;
  getAccessToken: () => string | undefined;
  refresh: () => Promise<boolean>;
  getCsrfToken?: () => string | undefined;
  /** 仅 Cookie 会话启用。票据暂时不可读时通知界面，不发起刷新或重试。 */
  onBrowserSessionUnavailable?: () => void;
}

export interface RequestOptions {
  retryUnauthorized?: boolean;
  /** 公开端点：不附带 Bearer，避免 401 触发会话刷新并误清其他标签页登录态。 */
  skipAuthentication?: boolean;
  /** 追加请求头；同名头不覆盖 init 或已合并值。 */
  headers?: HeadersInit;
}

export interface HttpClient {
  configureAuthentication(bridge?: AuthenticationBridge): void;
  configureRequestLocale(provider?: () => string): void;
  request<T>(
    path: string,
    init?: RequestInit,
    signal?: AbortSignal,
    options?: RequestOptions
  ): Promise<T>;
  requestBlob(
    path: string,
    init?: RequestInit,
    signal?: AbortSignal,
    options?: RequestOptions
  ): Promise<Blob>;
  requestResponse(
    path: string,
    init?: RequestInit,
    signal?: AbortSignal,
    options?: RequestOptions
  ): Promise<Response>;
}

/** 创建携带凭据的 Full.NET 浏览器 HTTP 客户端；各管理端只注入 API 基址。 */
export function createHttpClient(apiBaseUrl = ''): HttpClient {
  let authentication: AuthenticationBridge | undefined;
  let refreshInFlight: { generation?: number; result: Promise<boolean> } | undefined;
  let requestLocale: (() => string) | undefined;

  function configureAuthentication(bridge?: AuthenticationBridge): void {
    authentication = bridge;
    refreshInFlight = undefined;
  }

  function configureRequestLocale(provider?: () => string): void {
    requestLocale = provider;
  }

  async function request<T>(
    path: string,
    init: RequestInit = {},
    signal?: AbortSignal,
    options: RequestOptions = {}
  ): Promise<T> {
    const response = await sendWithRefresh(path, init, signal, options);

    if (!response.ok) {
      throw await readProblemDetails(response);
    }

    if (response.status === 204) {
      return undefined as T;
    }

    return await response.json() as T;
  }

  async function requestBlob(
    path: string,
    init: RequestInit = {},
    signal?: AbortSignal,
    options: RequestOptions = {}
  ): Promise<Blob> {
    const response = await sendWithRefresh(path, init, signal, options);

    if (!response.ok) {
      throw await readProblemDetails(response);
    }

    return await response.blob();
  }

  async function requestResponse(
    path: string,
    init: RequestInit = {},
    signal?: AbortSignal,
    options: RequestOptions = {}
  ): Promise<Response> {
    return sendWithRefresh(path, init, signal, options);
  }

  /** JSON、下载与流式请求共用一次刷新。等待期间的退出或重新认证会使本次请求失效。 */
  async function sendWithRefresh(
    path: string,
    init: RequestInit,
    signal: AbortSignal | undefined,
    options: RequestOptions
  ): Promise<Response> {
    const bridge = authentication;
    const generation = bridge?.getSessionGeneration?.();
    const isCurrent = () => authentication === bridge && bridge?.getSessionGeneration?.() === generation;
    const attempt = async () => {
      const result = await send(path, init, signal, options);
      if (result.status === 503 && !options.skipAuthentication && bridge?.onBrowserSessionUnavailable) {
        // 同时核实 HTTP 状态和机器码，普通服务过载不改变会话。读取响应副本期间可能已重新登录。
        const problem = await readProblemDetails(result);
        if (problem.status === 503 && problem.code === 'identity.browser.session_unavailable' && isCurrent()) {
          bridge.onBrowserSessionUnavailable();
        }
      }
      return result;
    };
    const response = await attempt();
    if (response.status !== 401 || options.retryUnauthorized === false || options.skipAuthentication || !bridge) {
      return response;
    }

    if (!isCurrent()) return response;
    if (!refreshInFlight || refreshInFlight.generation !== generation) {
      const operation = { generation, result: bridge.refresh().finally(() => {
        if (refreshInFlight === operation) refreshInFlight = undefined;
      }) };
      refreshInFlight = operation;
    }
    if (!await refreshInFlight.result || !isCurrent()) return response;
    return attempt();
  }

  async function send(
    path: string,
    init: RequestInit,
    signal: AbortSignal | undefined,
    options: RequestOptions = {}
  ): Promise<Response> {
    const headers = new Headers(init.headers);
    if (options.headers !== undefined) {
      // 只补充缺失头，避免覆盖 Operation 已声明的 content-type / accept。
      new Headers(options.headers).forEach((value, key) => {
        if (!headers.has(key)) {
          headers.set(key, value);
        }
      });
    }
    if (
      init.body !== undefined
      && init.body !== null
      && typeof init.body === 'string'
      && !headers.has('content-type')
    ) {
      headers.set('content-type', 'application/json');
    }

    if (!headers.has('accept')) {
      headers.set('accept', 'application/json');
    }
    headers.set('accept-language', requestLocale?.() ?? 'zh-CN');

    if (!options.skipAuthentication) {
      const csrf = authentication?.getCsrfToken?.();
      if (csrf && !['GET', 'HEAD', 'OPTIONS'].includes((init.method ?? 'GET').toUpperCase())) {
        headers.set('X-CSRF-Token', csrf);
      }
      const accessToken = authentication?.getAccessToken();
      if (accessToken && !headers.has('authorization')) {
        headers.set('authorization', `Bearer ${accessToken}`);
      }
    }

    const requestSignal = signal ?? init.signal;
    try {
      return await fetch(`${apiBaseUrl}${path}`, {
        ...init,
        credentials: 'include',
        headers,
        signal: requestSignal
      });
    } catch (error: unknown) {
      if (!requestSignal?.aborted && error instanceof TypeError) {
        throw new FullNetNetworkError();
      }
      throw error;
    }
  }

  return {
    configureAuthentication,
    configureRequestLocale,
    request,
    requestBlob,
    requestResponse
  };
}
