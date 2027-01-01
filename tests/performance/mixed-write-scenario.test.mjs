import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import test from 'node:test';

const source = name => ['lib/isolated-workload', 'scenarios/' + name]
  .map(file => readFileSync(new URL('../../eng/load/k6/' + file + '.js', import.meta.url), 'utf8')).join('\n')
  .replace(/^import .*;$/gm, '').replace('export default function', 'function run')
  .replaceAll('export const ', 'const ').replaceAll('export function ', 'function ');
const fixture = { userId: '00000000-0000-7000-a000-000000000001', bearerToken: 'fixture-only' };
function subject(env = {}, mutate = (_, body) => body, status = 200, name = 'mixed-write') {
  const calls = [], errors = [];
  const exec = { scenario: { iterationInTest: 0 }, vu: { idInTest: 1 },
    test: { abort(message) { throw new Error(message); } } };
  let grid = { gridKey: 'identity.users', schemaVersion: 2, version: 0, columns: [] };
  function send(url, params, payload) {
    assert.equal(params.redirects, 0);
    assert.equal(params.headers.Authorization, 'Bearer ' + fixture.bearerToken);
    const action = params.tags.operation;
    calls.push({ action, url, payload });
    if (action === "write") {
      assert.equal(payload.version, grid.version);
      grid = { ...grid, version: grid.version + 1, columns: payload.columns };
    }
    const body = url.endsWith('/host-health') ? { backlog: { pendingCount: 1, dueRetryCount: 0 }, workers: [] } :
      url.endsWith('/host-inbox-messages') ? { title: payload.title, id: fixture.userId, status: 'unread' } :
      url.endsWith('/me') ? { id: fixture.userId, permissions: [] } :
      url.endsWith('identity.users') ? grid :
      url.endsWith('/host-dashboard-summary') ? { businessEntries: [], recentActivities: [] } :
      url.endsWith('/unread-count') ? { unreadCount: 0 } :
      url.endsWith('/todos/mine?page=1&pageSize=20') ? { page: 1, pageSize: 20, items: [], total: 0 } : null;
    return { status: action === 'send' && status === 200 ? 201 : status, json: () => mutate(action, body) };
  }
  const api = vm.runInNewContext(source(name) + '\n;({run,handleSummary,options})', {
    __ENV: { FULLNET_BASE_URL: 'https://fixture', FULLNET_MIXED_ISOLATED_ORIGIN: 'https://fixture',
      FULLNET_MIXED_VUS: '1', FULLNET_MIXED_ACCOUNTS_JSON: JSON.stringify([fixture]), ...env },
    exec, SharedArray: function (_, create) { return create(); },
    open: path => readFileSync(new URL('../../eng/load/k6/scenarios/' + path, import.meta.url), 'utf8'),
    baseUrl: () => 'https://fixture', databaseProvider: () => 'SqlServer', assertNeverTreatVuAsInFlight() {},
    http: { get: send, post: (url, body, params) => send(url, params, JSON.parse(body)), put: (url, body, params) => send(url, params, JSON.parse(body)) },
    check: (body, checks) => Object.values(checks).every(fn => fn(body)), sleep() {},
    httpErrorRate: { add: failed => errors.push(failed) },
  });
  return { ...api, calls, errors, step(i) { exec.scenario.iterationInTest = i; api.run(); } };
}

test('20 operations preserve proportions and write successive versions', () => {
  const app = subject();
  for (let i = 0; i < 20; i++) app.step(i);
  const count = key => app.calls.filter(call => call.action === key).length;
  assert.deepEqual(['identity','grid','dashboard','write','workflow','inbox'].map(count), [4,6,3,3,2,2]);
  assert.deepEqual(app.calls.filter(call => call.payload).map(call => call.payload.version), [0,1,2]);
  assert.equal(app.errors.filter(Boolean).length, 0);
});
test('first write verifies user and primes version, mismatch or conflict stops measurement', () => {
  const app = subject();
  app.step(3);
  assert.deepEqual(app.calls.map(call => call.action), ['verify','prime','write']);
  const wrong = subject({}, () => ({ id: 'other', permissions: [] }));
  assert.throws(() => wrong.step(3), /verify failed/);
  assert.equal(wrong.calls.length, 1);
  const stale = subject({}, (action, body) => action === 'write' ? { ...body, version: 0 } : body);
  assert.throws(() => stale.step(3), /write failed/);
  assert.equal(stale.errors.at(-1), true);
});
test('rejects missing isolation, shared accounts, malformed bodies and failed HTTP requests', () => {
  assert.throws(() => subject({ FULLNET_MIXED_ISOLATED_ORIGIN: '' }), /isolated/);
  assert.throws(() => subject({ FULLNET_MIXED_VUS: '2' }), /per VU/);
  assert.throws(() => subject({ FULLNET_MIXED_ACCOUNTS_JSON: JSON.stringify([fixture, fixture]) }), /Distinct/);
  for (const status of [0, 302, 401, 403, 409, 429, 503]) {
    assert.throws(() => subject({}, undefined, status).step(0), /identity failed/);
  }
  for (const index of [0,1,2,3,4,7]) {
    const app = subject({}, (action, body) => ['verify','prime'].includes(action) ? body : {});
    assert.throws(() => app.step(index), /failed/);
  }
});
test('summary retains real k6 drops, no credentials or synthetic in-flight observations', () => {
  const app = subject({ FULLNET_LOAD_MODEL: 'open_loop', FULLNET_ACTUAL_ACTIVE_REQUESTS: '2000' });
  assert.equal(app.options.thresholds.dropped_iterations[0], 'count==0');
  const { stdout } = app.handleSummary({ metrics: { dropped_iterations: { values: { count: 7 } } } });
  assert.ok(!stdout.includes(fixture.bearerToken));
  const summary = JSON.parse(stdout);
  assert.equal(summary.actualActiveRequests, null);
  assert.equal(summary.droppedIterations, 7);
  assert.equal(summary.capacityStatus, 'Capacity-not-verified');
});

test('audit logging drives actual B1 mutations and B2 reads', () => {
  const app = subject({}, undefined, 200, 'audit-logging');
  for (let i = 0; i < 4; i++) app.step(i);
  assert.deepEqual(app.calls.map(c => c.action), ['identity', 'prime', 'write', 'identity', 'write']);
  assert.equal(JSON.parse(app.handleSummary({ metrics: {} }).stdout).scenario, 'audit-logging');
});

test('outbox probe only addresses the verified account and enforces its global iteration bound', () => {
  const name = 'outbox-jobs-backlog';
  assert.throws(() => subject({}, undefined, 200, name), /MAX_ITERATIONS/);
  const env = { FULLNET_OUTBOX_MAX_ITERATIONS: '2' };
  const app = subject(env, undefined, 200, name);
  app.step(0);
  app.step(1);
  assert.deepEqual(app.calls.map(c => c.action), ['verify', 'jobs', 'send']);
  assert.equal(app.calls.at(-1).payload.recipientUserId, fixture.userId);
  assert.throws(() => app.step(2), /iteration limit/);
  assert.equal(app.calls.length, 3);
  const wrong = subject(env, (action, body) => action === 'send' ? {} : body, 200, name);
  assert.throws(() => wrong.step(1), /send failed/);
  const denied = subject(env, undefined, 403, name);
  assert.throws(() => denied.step(1), /verify failed/);
  assert.equal(denied.calls.length, 1);
});

test('two thousand synthetic VUs can use ordered batches with cross-batch uniqueness', () => {
  const env = { FULLNET_MIXED_ACCOUNTS_JSON: '', FULLNET_MIXED_VUS: '2000' };
  for (let part = 20; part > 0; part--) {
    env['FULLNET_MIXED_ACCOUNTS_PART_' + part] = JSON.stringify(Array.from({ length: 100 }, (_, offset) => {
      const n = (part - 1) * 100 + offset;
      return n ? { userId: '00000000-0000-7000-a000-' + String(n + 1).padStart(12, '0'), bearerToken: 'generated-' + n } : fixture;
    }));
  }
  subject(env).step(0);
  assert.throws(() => subject({ ...env, FULLNET_MIXED_ACCOUNTS_JSON: '[]' }), /one test account source/);
  assert.throws(() => subject({ ...env, FULLNET_MIXED_ACCOUNTS_PART_21: JSON.stringify([fixture]) }), /Distinct/);
  delete env.FULLNET_MIXED_ACCOUNTS_PART_4;
  assert.throws(() => subject(env), /missing test account batch/);
});
