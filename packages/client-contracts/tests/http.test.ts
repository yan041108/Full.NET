import { afterEach, describe, expect, it, vi } from 'vitest';
import { createHttpClient } from '../src/http';

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('headless HTTP 客户端', () => {
  const ticketCode = 'identity.browser.session_unavailable';

  it.each(['common.dependency.unavailable', 'common.database.capacity_exhausted'])(
    '%s 不刷新会话、不清票据、不自动重放写操作', async code => {
      const http = createHttpClient();
      const refresh = vi.fn();
      const unavailable = vi.fn();
      http.configureAuthentication({ getAccessToken: () => 'test', refresh, onBrowserSessionUnavailable: unavailable });
      const fetch = vi.fn().mockResolvedValue(Response.json({ status: 503, code }, { status: 503 }));
      vi.stubGlobal('fetch', fetch);
      const response = await http.requestResponse('/protected', { method: 'POST' });
      expect(response.status).toBe(503);
      expect(await response.json()).toEqual({ status: 503, code });
      expect(fetch).toHaveBeenCalledTimes(1);
      expect(refresh).not.toHaveBeenCalled();
      expect(unavailable).not.toHaveBeenCalled();
    });

  it.each(['request', 'requestBlob', 'requestResponse'] as const)(
    '%s 收到票据 503 时通知当前会话一次，保留原始响应且不重放', async method => {
      const http = createHttpClient();
      const unavailable = vi.fn();
      const refresh = vi.fn();
      http.configureAuthentication({ getAccessToken: () => undefined, refresh, onBrowserSessionUnavailable: unavailable });
      const body = { status: 503, code: ticketCode };
      const fetch = vi.fn().mockResolvedValue(Response.json(body, { status: 503 }));
      vi.stubGlobal('fetch', fetch);
      const pending = http[method]('/protected', { method: 'POST' });
      if (method === 'requestResponse') expect(await (await pending as Response).json()).toEqual(body);
      else await expect(pending).rejects.toMatchObject(body);
      expect(unavailable).toHaveBeenCalledOnce();
      expect(refresh).not.toHaveBeenCalled();
      expect(fetch).toHaveBeenCalledOnce();
    });

  it('普通故障、状态不符、公开请求和上一代会话的响应都不能触发票据恢复', async () => {
    const http = createHttpClient();
    let generation = 0;
    const unavailable = vi.fn();
    http.configureAuthentication({ getSessionGeneration: () => generation, getAccessToken: () => undefined,
      refresh: vi.fn(), onBrowserSessionUnavailable: unavailable });
    const outage = () => Response.json({ code: ticketCode, status: 503 }, { status: 503 });
    vi.stubGlobal('fetch', vi.fn()
      .mockResolvedValueOnce(Response.json({ status: 503, code: 'http.unavailable' }, { status: 503 }))
      .mockResolvedValueOnce(Response.json({ status: 500, code: ticketCode }, { status: 503 }))
      .mockResolvedValueOnce(Response.json({ status: 503, code: ticketCode }, { status: 500 }))
      .mockResolvedValueOnce(outage()).mockResolvedValueOnce(outage()));
    for (let i = 0; i < 3; i++) await http.requestResponse('/protected');
    await http.requestResponse('/public', {}, undefined, { skipAuthentication: true });
    const late = http.requestResponse('/protected');
    generation++;
    await late;
    expect(unavailable).not.toHaveBeenCalled();
  });

  it('401 刷新成功后重试遇到票据 503 也会停止并提示重连', async () => {
    const http = createHttpClient();
    const unavailable = vi.fn();
    const refresh = vi.fn().mockResolvedValue(true);
    http.configureAuthentication({ getAccessToken: () => undefined, refresh, onBrowserSessionUnavailable: unavailable });
    const fetch = vi.fn().mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(Response.json({ status: 503, code: ticketCode }, { status: 503 }));
    vi.stubGlobal('fetch', fetch);
    await expect(http.request('/protected')).rejects.toMatchObject({ status: 503 });
    expect(refresh).toHaveBeenCalledOnce();
    expect(unavailable).toHaveBeenCalledOnce();
    expect(fetch).toHaveBeenCalledTimes(2);
  });

  it.each(['request', 'requestBlob', 'requestResponse'] as const)(
    '%s 收到上一代会话迟到的 401 时不借用新会话刷新或重试', async method => {
      const http = createHttpClient();
      let generation = 1;
      const refresh = vi.fn().mockResolvedValue(true);
      http.configureAuthentication({ getSessionGeneration: () => generation, getAccessToken: () => 'access', refresh });
      const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 401 }));
      vi.stubGlobal('fetch', fetchMock);
      const pending = http[method]('/protected', { method: 'POST' });
      generation++;
      if (method === 'requestResponse') await expect(pending).resolves.toMatchObject({ status: 401 });
      else await expect(pending).rejects.toMatchObject({ status: 401 });
      expect(refresh).not.toHaveBeenCalled();
      expect(fetchMock).toHaveBeenCalledOnce();
    });

  it('刷新过程中会话被清理时不重放旧请求', async () => {
    const http = createHttpClient();
    let generation = 1;
    const refresh = vi.fn(async () => { generation++; return true; });
    http.configureAuthentication({ getSessionGeneration: () => generation, getAccessToken: () => 'access', refresh });
    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 401 }));
    vi.stubGlobal('fetch', fetchMock);
    await expect(http.request('/protected', { method: 'POST' })).rejects.toMatchObject({ status: 401 });
    expect(refresh).toHaveBeenCalledOnce();
    expect(fetchMock).toHaveBeenCalledOnce();
  });

  it('公开请求的 401 不触发刷新', async () => {
    const http = createHttpClient();
    const refresh = vi.fn().mockResolvedValue(true);
    http.configureAuthentication({ getAccessToken: () => 'access', refresh });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 401 })));
    await expect(http.request('/public', {}, undefined, { skipAuthentication: true })).rejects.toMatchObject({ status: 401 });
    expect(refresh).not.toHaveBeenCalled();
  });

  it('失败响应抛出稳定 ProblemDetails 错误码', async () => {
    const http = createHttpClient();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({
      status: 403,
      code: 'authorization.denied',
      traceId: 'trace-shared'
    }), {
      status: 403,
      headers: { 'content-type': 'application/problem+json' }
    })));

    await expect(http.request('/api/v1/me')).rejects.toMatchObject({
      code: 'authorization.denied',
      traceId: 'trace-shared'
    });
  });

  it('损坏错误响应降级为统一错误而不泄露解析异常', async () => {
    const http = createHttpClient();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('{broken', {
      status: 502,
      statusText: 'Bad Gateway',
      headers: { 'content-type': 'application/problem+json' }
    })));

    await expect(http.request('/api/v1/me')).rejects.toEqual({
      status: 502,
      code: 'http.unexpected_response',
      title: 'Bad Gateway'
    });
  });

  it('并发 401 只刷新一次并各自重放一次', async () => {
    const http = createHttpClient();
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockImplementation(() => Promise.resolve(new Response(
        JSON.stringify({ ok: true }),
        {
          status: 200,
          headers: { 'content-type': 'application/json' }
        })));
    const refresh = vi.fn().mockResolvedValue(true);
    vi.stubGlobal('fetch', fetchMock);
    http.configureAuthentication({
      getAccessToken: () => 'access-token',
      refresh
    });

    await Promise.all([http.request('/first'), http.request('/second')]);

    expect(refresh).toHaveBeenCalledTimes(1);
    expect(fetchMock).toHaveBeenCalledTimes(4);
  });

  it('JSON 字符串请求体自动补充 application/json', async () => {
    const http = createHttpClient();
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify({ ok: true }), {
      status: 200,
      headers: { 'content-type': 'application/json' }
    }));
    vi.stubGlobal('fetch', fetchMock);

    await http.request('/api/v1/me/password', {
      method: 'POST',
      body: JSON.stringify({ currentPassword: 'old', newPassword: 'new' })
    }, undefined, { retryUnauthorized: false });

    const [, init] = fetchMock.mock.calls[0];
    expect(new Headers(init.headers).get('content-type')).toBe('application/json');
  });

  it('RequestOptions.headers 只补充缺失头且不覆盖 init', async () => {
    const http = createHttpClient();
    const fetchMock = vi.fn().mockResolvedValue(new Response(JSON.stringify({ ok: true }), {
      status: 200,
      headers: { 'content-type': 'application/json' }
    }));
    vi.stubGlobal('fetch', fetchMock);

    await http.request('/api/v1/auth/refresh', {
      method: 'POST',
      headers: { 'content-type': 'application/json' }
    }, undefined, {
      retryUnauthorized: false,
      headers: {
        'X-CSRF-Token': 'csrf-token',
        'content-type': 'text/plain'
      }
    });

    const [, init] = fetchMock.mock.calls[0];
    const headers = new Headers(init.headers);
    expect(headers.get('content-type')).toBe('application/json');
    expect(headers.get('X-CSRF-Token')).toBe('csrf-token');
  });
});
