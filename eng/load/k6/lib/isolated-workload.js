import http from 'k6/http';
import { check, sleep } from 'k6';
import { SharedArray } from 'k6/data';
import exec from 'k6/execution';
import { baseUrl, databaseProvider, assertNeverTreatVuAsInFlight } from './config.js';
import { httpErrorRate } from './metrics.js';

// 仅允许显式指定的隔离环境及可丢弃账号。写入前逐 VU 验证身份，不复用他人的行版本。
const origin = baseUrl();
if (!__ENV.FULLNET_BASE_URL || __ENV.FULLNET_MIXED_ISOLATED_ORIGIN !== origin ||
    !/^https?:\/\/[a-zA-Z0-9.-]+(?::\d+)?$/.test(origin)) {
  throw new Error('Confirm an isolated FULLNET_MIXED_ISOLATED_ORIGIN matching FULLNET_BASE_URL');
}
const profileName = __ENV.FULLNET_LOAD_PROFILE || '2k';
const profiles = new SharedArray('profiles', () => [
  JSON.parse(open('../../profiles/2k.json')), JSON.parse(open('../../profiles/soak.json')),
]);
const profile = profiles.find(item => item.name === profileName);
if (!profile) throw new Error('Unknown mixed-write profile');
assertNeverTreatVuAsInFlight(profile);
const provider = databaseProvider();
const model = __ENV.FULLNET_LOAD_MODEL || 'closed_loop';
if (!['open_loop', 'closed_loop'].includes(model)) throw new Error('Unknown load model');
const openLoop = model === 'open_loop';
const size = Number(__ENV.FULLNET_MIXED_VUS ?? (openLoop ? profile.openLoop.maxVUs : profile.closedLoop.vus));
if (!Number.isSafeInteger(size) || size < 1 || size > 2147483647) throw new Error('Invalid mixed-write VU count');
const accounts = new SharedArray('mixed-accounts', () => {
  // 用连续编号的小批次避免单个环境变量过长。仅在共享数组初始化时合并，所有批次共同去重。
  const raw = __ENV.FULLNET_MIXED_ACCOUNTS_JSON;
  const prefix = 'FULLNET_MIXED_ACCOUNTS_PART_';
  const parts = Object.keys(__ENV).filter(key => key.startsWith(prefix));
  if (raw && parts.length) throw new Error('Only one test account source is allowed');
  const input = [];
  for (let index = 1; index <= (parts.length || 1); index++) {
    let batch;
    try { batch = JSON.parse(parts.length ? __ENV[prefix + index] : raw); }
    catch { throw new Error('Invalid or missing test account batch'); }
    if (!Array.isArray(batch) || !batch.length) throw new Error('Nonempty test account batch required');
    for (const entry of batch) input.push(entry);
  }
  if (input.length < size) throw new Error('One isolated account required per VU');
  const ids = new Set(), tokens = new Set();
  return input.map(entry => {
    const { userId, bearerToken } = entry ?? {};
    if (typeof userId !== 'string' || !/^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(userId) ||
        typeof bearerToken !== 'string' || !/^[A-Za-z0-9._~-]+$/.test(bearerToken) ||
        ids.has(userId.toLowerCase()) || tokens.has(bearerToken)) throw new Error('Distinct test accounts required');
    ids.add(userId.toLowerCase());
    tokens.add(bearerToken);
    return { id: userId.toLowerCase(), bearerToken };
  });
});

const plan = openLoop ? {
  executor: 'constant-arrival-rate', rate: profile.openLoop.arrivalRatePerSecond, timeUnit: '1s',
  preAllocatedVUs: Math.min(size, profile.openLoop.preAllocatedVUs), maxVUs: size,
} : { executor: 'constant-vus', vus: size };
export const workloadOptions = {
  scenarios: { [model]: { ...plan, duration: profile.phases.steady } },
  thresholds: { ...profile.thresholds, checks: ['rate==1'], ...(openLoop ? { dropped_iterations: ['count==0'] } : {}) },
};

// 每 20 次业务操作覆盖六类流量。单独标记首次身份和版本读取，避免将其算作预期业务比例。
const mix = [
  'identity', 'grid', 'dashboard', 'write', 'workflow', 'grid', 'identity', 'inbox', 'grid', 'dashboard',
  'identity', 'write', 'grid', 'workflow', 'grid', 'identity', 'dashboard', 'inbox', 'write', 'grid',
];
const gridPath = '/api/v1/me/grid-preferences/identity.users';
const validGrid = body => body?.gridKey === 'identity.users' && body.schemaVersion === 2 &&
  Number.isSafeInteger(body.version) && body.version >= 0 && Array.isArray(body.columns);
let verified = false;
let version;

function request(account, operation, path, valid, payload) {
  const params = {
    headers: { Authorization: `Bearer ${account.bearerToken}`, 'Content-Type': 'application/json' },
    tags: { operation, provider, profile: profile.name, model }, redirects: 0, timeout: profile.requestTimeout,
  };
  const create = operation === 'send';
  const response = create ? http.post(origin + path, JSON.stringify(payload), params)
    : payload ? http.put(origin + path, JSON.stringify(payload), params) : http.get(origin + path, params);
  let body;
  if (response.status === (create ? 201 : 200)) {
    try { body = response.json(); } catch { /* 非 JSON 与错误响应同样终止测量。 */ }
  }
  const ok = check(body, { [operation]: value => Boolean(value && valid(value)) });
  httpErrorRate.add(!ok, { operation });
  if (!ok) exec.test.abort(`Isolated operation ${operation} failed (HTTP ${response.status})`);
  return body;
}

export function runOperation(scenario) {
  const account = accounts[exec.vu.idInTest - 1];
  if (!account) return exec.test.abort('Unassigned mixed-write VU');
  const iteration = exec.scenario.iterationInTest;
  const action = scenario === 'mixed-write' ? mix[iteration % mix.length] :
    scenario === 'audit-logging' ? (iteration % 2 === 0 ? 'identity' : 'write') :
    (iteration % 10 === 0 ? 'jobs' : 'send');
  if (!verified || action === 'identity') {
    request(account, action === 'identity' ? action : 'verify', '/api/v1/me',
      body => typeof body.id === 'string' && body.id.toLowerCase() === account.id && Array.isArray(body.permissions));
    verified = true;
  }
  if (action === 'grid' || (action === 'write' && version === undefined)) {
    version = request(account, action === 'grid' ? action : 'prime', gridPath,
      body => validGrid(body) && (version === undefined || body.version === version)).version;
  }
  if (action === 'write') {
    const width = version % 2 ? 200 : 180;
    const columns = [{ columnKey: 'phone', order: 0, width, visible: true, fixed: null }];
    version = request(account, action, gridPath, body => validGrid(body) && body.version === version + 1 &&
      body.columns.some(column => column?.columnKey === 'phone' && column.width === width),
    { schemaVersion: 2, columns, version }).version;
  } else if (action === 'dashboard') {
    request(account, action, '/api/v1/platform/host-dashboard-summary',
      body => Array.isArray(body.businessEntries) && Array.isArray(body.recentActivities));
  } else if (action === 'workflow') {
    request(account, action, '/api/v1/workflow/todos/mine?page=1&pageSize=20',
      body => body.page === 1 && body.pageSize === 20 && Array.isArray(body.items) &&
        body.items.length <= 20 && Number.isSafeInteger(body.total) && body.total >= body.items.length);
  } else if (action === 'inbox') {
    request(account, action, '/api/v1/notifications/my-inbox-messages/unread-count',
      body => Number.isSafeInteger(body.unreadCount) && body.unreadCount >= 0);
  }
  if (action === 'send') {
    // 只投递给已校验的当前测试用户。每条消息与修复事件同事务提交，不接外部通知渠道。
    const title = 'load-' + iteration;
    request(account, action, '/api/v1/notifications/host-inbox-messages',
      body => body.title === title && body.status === 'unread' && typeof body.id === 'string' &&
        /^[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}$/i.test(body.id),
      { recipientUserId: account.id, title, content: 'outbox fixture' });
  } else if (action === 'jobs') {
    request(account, action, '/api/v1/jobs/host-health',
      body => Number.isSafeInteger(body.backlog?.pendingCount) && body.backlog.pendingCount >= 0 &&
        Number.isSafeInteger(body.backlog.dueRetryCount) && body.backlog.dueRetryCount >= 0 && Array.isArray(body.workers));
  }
  sleep(profile.thinkTimeSeconds);
}

export function summarizeWorkload(scenario, data) {
  return { stdout: JSON.stringify({
    scenario, profile: profile.name, provider, model, plan,
    targetInFlight: profile.targetInFlight, actualActiveRequests: null,
    droppedIterations: data.metrics.dropped_iterations?.values?.count ?? null,
    evidenceStatus: 'Incomplete', capacityStatus: 'Capacity-not-verified', metrics: data.metrics,
  }, null, 2) };
}
