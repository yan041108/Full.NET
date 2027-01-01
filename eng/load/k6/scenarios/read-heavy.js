import http from 'k6/http';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';
import exec from 'k6/execution';
import { Counter, Gauge } from 'k6/metrics';
import { baseUrl, databaseProvider, assertNeverTreatVuAsInFlight, requireEnv } from '../lib/config.js';
import { httpErrorRate } from '../lib/metrics.js';
import { readDurationMs, readOpenRampSeconds, readThresholds } from '../lib/read-plan.mjs';

/**
 * 测量受保护的当前用户读取。健康检查由环境预检负责。
 */
const profileName = __ENV.FULLNET_LOAD_PROFILE || '2k';
const profiles = new SharedArray('profiles', () => [
  JSON.parse(open('../../profiles/2k.json')),
  JSON.parse(open('../../profiles/soak.json')),
]);
const profile = profiles.find((item) => item.name === profileName);
if (!profile) {
  throw new Error(`Unknown profile ${profileName}`);
}
assertNeverTreatVuAsInFlight(profile);

const provider = databaseProvider();
const summaryFile = __ENV.FULLNET_READ_SUMMARY_FILE;
const accountsJson = __ENV.FULLNET_READ_ACCOUNTS_JSON;
const accountsFile = __ENV.FULLNET_READ_ACCOUNTS_FILE;
const credentialUrl = __ENV.FULLNET_READ_SOAK_CREDENTIAL_URL;
const credentialKey = __ENV.FULLNET_READ_SOAK_CREDENTIAL_KEY;
const managedCredentials = credentialUrl !== undefined;
if (credentialKey !== undefined || managedCredentials) {
  if (profileName !== 'soak' || !/^http:\/\/127\.0\.0\.1:[1-9]\d{0,4}\/read-credential$/.test(credentialUrl) ||
      !/^[a-f0-9]{64}$/.test(credentialKey)) {
    throw new Error('Managed soak credentials require the local runner endpoint and key.');
  }
}
const credentialSources = [accountsJson !== undefined, accountsFile !== undefined,
  Boolean(__ENV.FULLNET_READ_BEARER_TOKEN), managedCredentials];
if (credentialSources.filter(Boolean).length > 1) {
  throw new Error('Supply either FULLNET_READ_ACCOUNTS_JSON, FULLNET_READ_ACCOUNTS_FILE, FULLNET_READ_BEARER_TOKEN or managed soak accounts.');
}
const accounts = accountsJson === undefined && accountsFile === undefined ? null : new SharedArray('read-heavy accounts', () => {
  const source = accountsFile === undefined ? 'FULLNET_READ_ACCOUNTS_JSON' : 'FULLNET_READ_ACCOUNTS_FILE';
  let contents = accountsJson;
  if (accountsFile !== undefined) {
    // 账号文件在 SharedArray 初始化中读取，并使用固定错误文本避免记录路径或凭据。
    try {
      contents = open(accountsFile).replace(/^\uFEFF/, '');
    } catch {
      throw new Error('Unable to read FULLNET_READ_ACCOUNTS_FILE');
    }
  }
  let input;
  try {
    input = JSON.parse(contents);
  } catch {
    throw new Error(`${source} must contain a JSON account array`);
  }
  if (!Array.isArray(input) || input.length === 0) {
    throw new Error(`${source} must contain a nonempty account array`);
  }
  const identities = new Set();
  const tokens = new Set();
  return input.map(entry => {
    const { userId, bearerToken } = entry ?? {};
    if (typeof userId !== 'string' || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(userId) ||
        typeof bearerToken !== 'string' || !/^[A-Za-z0-9._~-]+$/.test(bearerToken)) {
      throw new Error('Every read-heavy account must have a valid userId and bearerToken');
    }
    const id = userId.toLowerCase();
    if (identities.has(id) || tokens.has(bearerToken)) {
      throw new Error('Read-heavy accounts must have distinct user IDs and bearer tokens');
    }
    identities.add(id);
    tokens.add(bearerToken);
    return { id, bearerToken };
  });
});
const scenarioStart = new Gauge('fullnet_read_scenario_start_unix_ms');
let scenarioStartedAtMs;
const model = __ENV.FULLNET_LOAD_MODEL || 'closed_loop';
if (model !== 'open_loop' && model !== 'closed_loop') {
  throw new Error('FULLNET_LOAD_MODEL must be closed_loop or open_loop');
}

function positiveIntegerEnv(name, fallback) {
  const raw = __ENV[name];
  if (raw === undefined) return fallback;
  const value = Number(raw);
  if (!/^[1-9]\d*$/.test(raw) || value > 2_147_483_647) {
    throw new Error(`${name} must be a positive 32-bit integer`);
  }
  return value;
}

const targetMode = __ENV.FULLNET_READ_REQUIRE_TARGET ?? '0';
if (targetMode !== '0' && targetMode !== '1') {
  throw new Error('FULLNET_READ_REQUIRE_TARGET must be 0 or 1');
}
const requireTarget = targetMode === '1';
const rampSeconds = readOpenRampSeconds(__ENV.FULLNET_READ_OPEN_RAMP_SECONDS, model);
const rampMs = rampSeconds * 1_000;
const calibrationSeconds = positiveIntegerEnv('FULLNET_READ_CALIBRATION_SECONDS', undefined);
if (calibrationSeconds !== undefined &&
    (profileName !== '2k' || requireTarget || calibrationSeconds < 5 || calibrationSeconds > 120 ||
      __ENV.FULLNET_READ_OPEN_RAMP_SECONDS !== undefined)) {
  throw new Error('Read calibration requires the 2k profile, 5–120 seconds, and neither target mode nor an open-loop ramp.');
}
const duration = calibrationSeconds === undefined ? profile.phases.steady : `${calibrationSeconds}s`;
const plan = model === 'open_loop' ? openPlan() : {
  executor: 'constant-vus',
  vus: positiveIntegerEnv('FULLNET_READ_CLOSED_VUS', profile.closedLoop.vus),
};

function openPlan() {
  const rate = positiveIntegerEnv('FULLNET_READ_OPEN_RATE', profile.openLoop.arrivalRatePerSecond);
  const allocation = {
    timeUnit: '1s',
    preAllocatedVUs: positiveIntegerEnv('FULLNET_READ_OPEN_PREALLOCATED_VUS', profile.openLoop.preAllocatedVUs),
    maxVUs: positiveIntegerEnv('FULLNET_READ_OPEN_MAX_VUS', profile.openLoop.maxVUs),
  };
  if (!rampSeconds) return { ...allocation, executor: 'constant-arrival-rate', rate };

  // 同一开环执行器保留已经建立的连接，稳态从到达目标速率时开始计时。
  return {
    ...allocation,
    executor: 'ramping-arrival-rate',
    startRate: Math.min(100, rate),
    stages: [{ duration: `${rampSeconds}s`, target: rate }, { duration, target: rate }],
  };
}
if (model === 'open_loop' && plan.preAllocatedVUs > plan.maxVUs) {
  throw new Error('FULLNET_READ_OPEN_PREALLOCATED_VUS must not exceed FULLNET_READ_OPEN_MAX_VUS');
}
const maxVUs = plan.maxVUs ?? plan.vus;
// 每个 VU 同时只发送一个请求。VU 上限只用于排除无法达到目标的配置。
if (requireTarget && maxVUs < profile.targetInFlight) {
  throw new Error(`The ${model} VU ceiling of ${maxVUs} cannot support the ${profile.targetInFlight} in-flight target`);
}

const currentUserUrl = `${baseUrl()}/api/v1/me`;
const currentUserChecks = { 'current user returns expected payload': (valid) => valid };
const maxRememberedBodyLength = 32 * 1024;
let lastValidatedBody;
let managedAccount;
let nextCredentialReadAt;

function fetchManagedAccount() {
  const response = http.get(credentialUrl, {
    headers: { Authorization: `Bearer ${credentialKey}` }, redirects: 0,
    tags: { name: 'read-soak-credential' }, timeout: '12s',
  });
  let credential;
  try {
    if (response.status === 200) credential = response.json();
  } catch {
    // 令牌源响应可能含有凭据，失败只报告固定错误。
  }
  if (!credential || !/^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/.test(credential.userId) ||
      typeof credential.accessToken !== 'string' || !/^[A-Za-z0-9._~-]+$/.test(credential.accessToken) ||
      !Number.isSafeInteger(credential.expiresAtMs) || !Number.isSafeInteger(credential.renewAfterMs) ||
      credential.expiresAtMs <= Math.max(Date.now(), credential.renewAfterMs)) {
    exec.test.abort('Managed soak credential could not be obtained.');
  }
  return credential;
}

function selectManagedAccount(initial) {
  const now = Date.now();
  if (!managedAccount || now >= nextCredentialReadAt) {
    // 动态加入的虚拟用户只能复用仍处于首轮签发窗口的 setup 令牌。
    managedAccount = !managedAccount && initial && now < initial.renewAfterMs ? initial : fetchManagedAccount();
    // 将虚拟用户的切换均匀分散在有效期内，避免续接请求瞬间抢占读场景。
    const spreadMs = Math.max(1, Math.min(120_000, Math.floor((managedAccount.expiresAtMs - managedAccount.renewAfterMs) / 2)));
    nextCredentialReadAt = managedAccount.renewAfterMs + exec.vu.idInTest * 997 % spreadMs;
  }
  return { id: managedAccount.userId, bearerToken: managedAccount.accessToken };
}

// 失败计数只来自固定集合。区分爬坡与稳态，绝不把原始错误、路径、用户或服务端返回的任意码写入指标。
const failureKinds = ['transport', 'invalid_payload', 'unauthorized', 'forbidden', 'limited_with_retry',
  'limited_without_retry', 'database_capacity', 'dependency_unavailable', 'unavailable', 'timeout',
  'server_error', 'other_http'];
const failureCounters = {};
for (const window of rampSeconds ? ['ramp', 'steady'] : ['steady']) {
  for (const kind of failureKinds) {
    const key = window + '_' + kind;
    failureCounters[key] = new Counter('fullnet_read_failure_' + key);
  }
}

function readFailureKind(response) {
  switch (response.status) {
    case 0: return 'transport';
    case 200: return 'invalid_payload';
    case 401: return 'unauthorized';
    case 403: return 'forbidden';
    case 408:
    case 504: return 'timeout';
    case 429: return response.headers?.['Retry-After'] ? 'limited_with_retry' : 'limited_without_retry';
    case 503: {
      if (typeof response.body !== 'string' || response.body.length > 8192) return 'unavailable';
      try {
        const code = response.json()?.code;
        if (code === 'common.database.capacity_exhausted') return 'database_capacity';
        if (code === 'common.dependency.unavailable') return 'dependency_unavailable';
      } catch { /* 网关可以返回非 JSON 的 503，仍然是一次失败。 */ }
      return 'unavailable';
    }
    default: return response.status >= 500 ? 'server_error' : 'other_http';
  }
}

function isValidCurrentUser(response, expectedId) {
  if (response.status !== 200) return false;
  const raw = response.body;
  // 每个 VU 只复用最近一次成功校验且内容完全相同的有界响应。期望身份变化时重新校验。
  if (lastValidatedBody && raw === lastValidatedBody.raw && expectedId === lastValidatedBody.expectedId) {
    return true;
  }
  try {
    const body = response.json();
    const valid = typeof body?.id === 'string' && body.id.length > 0 && Array.isArray(body.permissions) &&
      (!expectedId || body.id.toLowerCase() === expectedId);
    if (valid && typeof raw === 'string' && raw.length <= maxRememberedBodyLength) {
      lastValidatedBody = { raw, expectedId };
    }
    return valid;
  } catch {
    return false;
  }
}

export const options = {
  scenarios: { [model]: rampSeconds ? plan : { ...plan, duration } },
  thresholds: readThresholds(profile, model, rampSeconds, managedCredentials),
};

let planChecked = !requireTarget && calibrationSeconds === undefined;
function verifyEffectivePlan() {
  if (planChecked) return;
  const scenarios = exec.test.options.scenarios;
  const effective = scenarios?.[model];
  const { stages, ...scalarPlan } = plan;
  if (!effective || Object.keys(scenarios).length !== 1 ||
      Object.entries(scalarPlan).some(([key, value]) => effective[key] !== value) ||
      (stages
        ? effective.stages?.length !== stages.length || stages.some(({ duration, target }, index) =>
            effective.stages[index].target !== target ||
              readDurationMs(effective.stages[index].duration) !== readDurationMs(duration))
        : readDurationMs(effective.duration) !== readDurationMs(duration))) {
    exec.test.abort('Effective k6 scenario differs from the read-heavy target plan');
  }
  planChecked = true;
}

export function setup() {
  verifyEffectivePlan();
  if (managedCredentials) return fetchManagedAccount();
  if (!accounts) requireEnv('FULLNET_READ_BEARER_TOKEN');
  return true;
}

export default function (verifiedInSetup) {
  // 使用 --no-setup 时，首个请求仍必须先校验 k6 最终采用的场景。
  if (verifiedInSetup !== true) verifyEffectivePlan();
  if ((summaryFile || rampSeconds) && scenarioStartedAtMs === undefined) {
    scenarioStartedAtMs = exec.scenario.startTime;
    if (summaryFile) scenarioStart.add(scenarioStartedAtMs);
  }
  // 使用跨 VU 的迭代编号，让同一轮请求依次分配给不同的限流主体。
  const account = managedCredentials ? selectManagedAccount(verifiedInSetup) : accounts?.[exec.scenario.iterationInTest % accounts.length];
  const bearer = account?.bearerToken ?? requireEnv('FULLNET_READ_BEARER_TOKEN');
  const phase = rampSeconds ? (Date.now() >= scenarioStartedAtMs + rampMs ? 'steady' : 'ramp') : null;
  const tags = { scenario: 'read-heavy', provider, profile: profile.name, model };
  if (managedCredentials) tags.name = 'read-heavy-request';
  if (phase) tags.phase = phase;
  const response = http.get(currentUserUrl, {
    headers: { Authorization: `Bearer ${bearer}` },
    redirects: 0,
    tags,
    timeout: profile.requestTimeout,
  });

  const ok = check(isValidCurrentUser(response, account?.id), currentUserChecks);
  if (!ok) failureCounters[(phase ?? 'steady') + '_' + readFailureKind(response)].add(1);
  if (phase) {
    httpErrorRate.add(!ok, { phase });
  } else {
    httpErrorRate.add(!ok);
  }

  if (model === 'closed_loop') {
    sleep(profile.thinkTimeSeconds);
  }
}

export function handleSummary(data) {
  const start = data.metrics.fullnet_read_scenario_start_unix_ms?.values;
  const summary = JSON.stringify({
    scenario: 'read-heavy',
    profile: profile.name,
    provider,
    model,
    targetInFlight: profile.targetInFlight,
    accountCount: managedCredentials ? 2 : accounts?.length ?? 1,
    generatorPlan: {
      requireTarget, ...plan, duration,
      ...(calibrationSeconds === undefined ? {} : { calibrationSeconds }),
      ...(managedCredentials ? { managedCredentials: true } : {}),
      ...(rampSeconds ? { rate: plan.stages[1].target, rampSeconds } : {}),
    },
    scenarioStartedAtMs: start?.min === start?.max ? start?.min ?? null : null,
    actualActiveRequests: null,
    droppedIterations: data.metrics.dropped_iterations?.values?.count ?? null,
    failureCounts: Object.fromEntries(Object.keys(failureCounters).map(key =>
      [key, data.metrics['fullnet_read_failure_' + key]?.values?.count ?? 0])),
    evidenceStatus: 'Incomplete',
    capacityStatus: 'Capacity-not-verified',
    metrics: data.metrics,
  }, null, 2);
  return summaryFile ? { [summaryFile]: summary } : { stdout: summary };
}
