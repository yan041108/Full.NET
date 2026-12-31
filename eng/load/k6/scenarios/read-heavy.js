import http from 'k6/http';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';
import exec from 'k6/execution';
import { Gauge } from 'k6/metrics';
import { baseUrl, databaseProvider, assertNeverTreatVuAsInFlight, requireEnv } from '../lib/config.js';
import { httpErrorRate } from '../lib/metrics.js';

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
const credentialSources = [accountsJson !== undefined, accountsFile !== undefined, Boolean(__ENV.FULLNET_READ_BEARER_TOKEN)];
if (credentialSources.filter(Boolean).length > 1) {
  throw new Error('Supply either FULLNET_READ_ACCOUNTS_JSON, FULLNET_READ_ACCOUNTS_FILE or FULLNET_READ_BEARER_TOKEN');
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
let scenarioStartRecorded = false;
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
const calibrationSeconds = positiveIntegerEnv('FULLNET_READ_CALIBRATION_SECONDS', undefined);
if (calibrationSeconds !== undefined &&
    (profileName !== '2k' || requireTarget || calibrationSeconds < 5 || calibrationSeconds > 120 ||
      __ENV.FULLNET_READ_OPEN_RAMP_SECONDS !== undefined)) {
  throw new Error('Read calibration requires the 2k profile, 5–120 seconds, and neither target mode nor an open-loop ramp.');
}
const duration = calibrationSeconds === undefined ? profile.phases.steady : `${calibrationSeconds}s`;
const plan = model === 'open_loop'
  ? {
      executor: 'constant-arrival-rate',
      rate: positiveIntegerEnv('FULLNET_READ_OPEN_RATE', profile.openLoop.arrivalRatePerSecond),
      timeUnit: '1s',
      preAllocatedVUs: positiveIntegerEnv('FULLNET_READ_OPEN_PREALLOCATED_VUS', profile.openLoop.preAllocatedVUs),
      maxVUs: positiveIntegerEnv('FULLNET_READ_OPEN_MAX_VUS', profile.openLoop.maxVUs),
    }
  : {
      executor: 'constant-vus',
      vus: positiveIntegerEnv('FULLNET_READ_CLOSED_VUS', profile.closedLoop.vus),
    };
if (model === 'open_loop' && plan.preAllocatedVUs > plan.maxVUs) {
  throw new Error('FULLNET_READ_OPEN_PREALLOCATED_VUS must not exceed FULLNET_READ_OPEN_MAX_VUS');
}
const maxVUs = plan.maxVUs ?? plan.vus;
// 每个 VU 同时只发送一个请求。VU 上限只用于排除无法达到目标的配置。
if (requireTarget && maxVUs < profile.targetInFlight) {
  throw new Error(`The ${model} VU ceiling of ${maxVUs} cannot support the ${profile.targetInFlight} in-flight target`);
}

export const options = {
  scenarios: { [model]: { ...plan, duration } },
  thresholds: model === 'open_loop'
    ? { ...profile.thresholds, dropped_iterations: ['count==0'] }
    : profile.thresholds,
};

let planChecked = !requireTarget && calibrationSeconds === undefined;
function verifyEffectivePlan() {
  if (planChecked) return;
  const scenarios = exec.test.options.scenarios;
  const effective = scenarios?.[model];
  const effectiveDuration = /^(?:(\d+)m)?(?:(\d+)s)?$/.exec(effective?.duration);
  const effectiveSeconds = effectiveDuration ? Number(effectiveDuration[1] ?? 0) * 60 + Number(effectiveDuration[2] ?? 0) : NaN;
  if (!effective || Object.keys(scenarios).length !== 1 ||
      Object.entries(plan).some(([key, value]) => effective[key] !== value) ||
      (calibrationSeconds !== undefined && effectiveSeconds !== calibrationSeconds)) {
    exec.test.abort('Effective k6 scenario differs from the read-heavy target plan');
  }
  planChecked = true;
}

export function setup() {
  verifyEffectivePlan();
  if (!accounts) requireEnv('FULLNET_READ_BEARER_TOKEN');
}

export default function () {
  // 使用 --no-setup 时，首个请求仍必须先校验 k6 最终采用的场景。
  verifyEffectivePlan();
  if (summaryFile && !scenarioStartRecorded) {
    scenarioStart.add(exec.scenario.startTime);
    scenarioStartRecorded = true;
  }
  // 使用跨 VU 的迭代编号，让同一轮请求依次分配给不同的限流主体。
  const account = accounts?.[exec.scenario.iterationInTest % accounts.length];
  const bearer = account?.bearerToken ?? requireEnv('FULLNET_READ_BEARER_TOKEN');
  const response = http.get(`${baseUrl()}/api/v1/me`, {
    headers: { Authorization: `Bearer ${bearer}` },
    redirects: 0,
    tags: {
      scenario: 'read-heavy',
      provider,
      profile: profile.name,
      model,
    },
    timeout: profile.requestTimeout,
  });

  const ok = check(response, {
    'current user returns expected payload': (r) => {
      if (r.status !== 200) return false;
      try {
        const body = r.json();
        return typeof body?.id === 'string' && body.id.length > 0 && Array.isArray(body.permissions) &&
          (!account || body.id.toLowerCase() === account.id);
      } catch {
        return false;
      }
    },
  });
  httpErrorRate.add(!ok);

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
    accountCount: accounts?.length ?? 1,
    generatorPlan: {
      requireTarget, ...plan, duration,
      ...(calibrationSeconds === undefined ? {} : { calibrationSeconds }),
    },
    scenarioStartedAtMs: start?.min === start?.max ? start?.min ?? null : null,
    actualActiveRequests: null,
    droppedIterations: data.metrics.dropped_iterations?.values?.count ?? null,
    evidenceStatus: 'Incomplete',
    capacityStatus: 'Capacity-not-verified',
    metrics: data.metrics,
  }, null, 2);
  return summaryFile ? { [summaryFile]: summary } : { stdout: summary };
}
