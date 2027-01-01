import { randomBytes } from 'node:crypto';
import { once } from 'node:events';
import { createServer } from 'node:http';

const userIdPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function readAccounts(json) {
  let input;
  try {
    input = JSON.parse(json);
  } catch {
    throw new Error('Soak credentials must be a JSON account array.');
  }
  if (!Array.isArray(input) || input.length !== 2 || input.some(account =>
    !account || typeof account.userId !== 'string' || !userIdPattern.test(account.userId) || typeof account.username !== 'string' ||
    !account.username.trim() || typeof account.password !== 'string' || !account.password)) {
    throw new Error('Soak requires two test accounts with valid user IDs, usernames and passwords.');
  }
  if (input[0].userId.toLowerCase() === input[1].userId.toLowerCase() ||
      input[0].username.trim().toLowerCase() === input[1].username.trim().toLowerCase()) {
    throw new Error('Soak test accounts must have distinct identities.');
  }
  return input;
}

export async function startReadSoakCredentials(baseUrl, accountsJson) {
  const target = new URL(baseUrl);
  if (!['http:', 'https:'].includes(target.protocol) || target.hostname !== '127.0.0.1' ||
      target.pathname !== '/' || target.username || target.password || target.search || target.hash) {
    throw new Error('Managed soak credentials require a local API origin at 127.0.0.1.');
  }
  const accounts = readAccounts(accountsJson);
  const controller = new AbortController();
  let issuances = 0;
  let current;
  let pending;

  async function login() {
    // 交替使用两个独立账号，以正常登录签发令牌并保留上一账号的有效会话。
    const { userId, username, password } = accounts[issuances % accounts.length];
    const response = await fetch(new URL('/api/v1/auth/login', target), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Origin: target.origin },
      body: JSON.stringify({ username, password }),
      redirect: 'error',
      signal: AbortSignal.any([controller.signal, AbortSignal.timeout(10_000)]),
    });
    if (!response.ok) {
      await response.body?.cancel();
      throw new Error(`Soak login failed with HTTP ${response.status}.`);
    }
    const body = await response.json().catch(() => null);
    const { accessToken, expiresAtUtc } = body ?? {};
    const now = Date.now();
    const expiresAtMs = Date.parse(expiresAtUtc);
    const lifetimeMs = expiresAtMs - now;
    if (typeof accessToken !== 'string' || !/^[A-Za-z0-9._~-]+$/.test(accessToken) ||
        !Number.isSafeInteger(expiresAtMs) || lifetimeMs < 30_000) {
      throw new Error('Soak login did not issue a usable access token.');
    }
    issuances++;
    return { userId: userId.toLowerCase(), accessToken, expiresAtMs, renewAfterMs: now + Math.floor(lifetimeMs * 0.7) };
  }

  current = await login();
  const key = randomBytes(32).toString('hex');
  const server = createServer({ requestTimeout: 12_000, headersTimeout: 5_000 }, async (request, response) => {
    response.setHeader('Cache-Control', 'no-store');
    if (request.method !== 'GET' || request.url !== '/read-credential' || request.headers.authorization !== `Bearer ${key}`) {
      response.writeHead(404).end();
      return;
    }

    try {
      if (Date.now() >= current.renewAfterMs) {
        // 同一轮只允许一次登录，避免多个虚拟用户同时改写新账号的活动会话。
        pending ??= login().then(credential => {
          current = credential;
          pending = undefined;
        });
        await pending;
      }
      response.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify(current));
    } catch {
      response.writeHead(503).end();
    }
  });
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  return {
    url: `http://127.0.0.1:${server.address().port}/read-credential`,
    key,
    get issuances() { return issuances; },
    async close() {
      controller.abort();
      const closed = once(server, 'close');
      server.close();
      server.closeAllConnections();
      await closed;
    },
  };
}
