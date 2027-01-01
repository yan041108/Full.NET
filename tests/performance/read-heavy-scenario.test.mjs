import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import vm from 'node:vm';
import { readDurationMs, readOpenRampSeconds, readThresholds } from '../../eng/load/k6/lib/read-plan.mjs';

const source = readFileSync(new URL('../../eng/load/k6/scenarios/read-heavy.js', import.meta.url), 'utf8')
  .replace(/import\s+[\s\S]*?\s+from\s+['"][^'"]+['"];\s*/g, '')
  .replace('export default function', 'function run')
  .replaceAll('export const ', 'const ').replaceAll('export function ', 'function ');
const profile = readFileSync(new URL('../../eng/load/profiles/2k.json', import.meta.url), 'utf8');
const soakProfile = readFileSync(new URL('../../eng/load/profiles/soak.json', import.meta.url), 'utf8');
const identityPayload = { id: 'd402cacb-22c4-465e-8ba0-34e9550ce651', permissions: [] };

function scenario({
  model = 'open_loop',
  token = 'fixture-token',
  status = 200,
  headers = {},
  body = () => undefined,
  json = () => identityPayload,
  overrides = {},
  accountFiles = new Map(),
  effectiveScenarios,
  credentialResponse,
} = {}) {
  const errors = [], requests = [], sleeps = [], fakeActive = [], fakeDropped = [], clock = [];
  const counters = {};
  let iteration = 0;
  let now = 1796260500500;
  const env = {
    FULLNET_LOAD_MODEL: model,
    FULLNET_READ_BEARER_TOKEN: token,
    FULLNET_ACTUAL_ACTIVE_REQUESTS: '2000',
    ...overrides,
  };
  const api = vm.runInNewContext(
    `${source}\n;({run, setup, handleSummary, options});`,
    {
      __ENV: env,
      Date: { now: () => now },
      readDurationMs,
      readOpenRampSeconds,
      readThresholds,
      SharedArray: function (_, create) { return create(); },
      open: (pathname) => {
        if (pathname === '../../profiles/2k.json') return profile;
        if (pathname === '../../profiles/soak.json') return soakProfile;
        if (accountFiles.has(pathname)) return accountFiles.get(pathname);
        throw new Error(`Fixture file not found: ${pathname}`);
      },
      baseUrl: () => 'https://fixture',
      databaseProvider: () => 'SqlServer',
      assertNeverTreatVuAsInFlight: () => {},
      exec: {
        scenario: { startTime: 1796260500500, get iterationInTest() { return iteration++; } },
        vu: { idInTest: 1 },
        test: {
          get options() { return { scenarios: effectiveScenarios ?? api.options.scenarios }; },
          abort: (message) => { throw new Error(message); },
        },
      },
      Counter: class {
        constructor(name) { this.name = name; }
        add(value) { (counters[this.name] ??= { values: { count: 0 } }).values.count += value; }
      },
      Gauge: class { add(value) { clock.push(value); } },
      requireEnv: (name) => {
        if (!env[name]) throw new Error(`Missing required env ${name}`);
        return env[name];
      },
      http: { get: (url, options) => {
        requests.push({ url, ...options });
        return options.tags.name === 'read-soak-credential' ? credentialResponse() : { status, headers, body: body(), json };
      } },
      check: (response, checks) => Object.values(checks).every((predicate) => predicate(response)),
      sleep: (seconds) => sleeps.push(seconds),
      httpErrorRate: { add: (value) => errors.push(value) },
      actualActiveRequests: { add: (value) => fakeActive.push(value) },
      arrivalRateDroppedIterations: { add: (value) => fakeDropped.push(value) },
    },
  );
  return { ...api, counters, errors, requests, sleeps, fakeActive, fakeDropped, clock, advance: (ms) => { now += ms; } };
}

test('read-heavy sends the fixture bearer to the current-user route in both load models', () => {
  for (const model of ['closed_loop', 'open_loop']) {
    const subject = scenario({ model });
    subject.setup();
    subject.run();
    assert.equal(subject.requests.length, 1);
    assert.equal(subject.requests[0].url, 'https://fixture/api/v1/me');
    assert.equal(subject.requests[0].headers.Authorization, 'Bearer fixture-token');
    assert.equal(subject.requests[0].redirects, 0);
    assert.deepEqual(subject.errors, [false]);
    assert.deepEqual(subject.sleeps, model === 'closed_loop' ? [0.01] : []);
  }
  assert.throws(() => scenario({ token: '' }).setup(), /FULLNET_READ_BEARER_TOKEN/);
  assert.throws(() => scenario({ model: 'invalid' }), /FULLNET_LOAD_MODEL/);
});

test('short calibration preserves the load budget and cannot use target or soak mode', () => {
  const field = 'FULLNET_READ_CALIBRATION_SECONDS';
  const sample = scenario({ overrides: { [field]: '20' } });
  sample.setup();
  assert.equal(sample.options.scenarios.open_loop.duration, '20s');
  assert.deepEqual([...sample.options.thresholds.http_req_duration], ['p(50)<200', 'p(95)<500', 'p(99)<1000']);
  const result = JSON.parse(sample.handleSummary({ metrics: {} }).stdout);
  assert.equal(result.generatorPlan.calibrationSeconds, 20);
  assert.equal(result.generatorPlan.requireTarget, false);
  assert.throws(() => scenario({ overrides: { [field]: '20', FULLNET_READ_REQUIRE_TARGET: '1' } }), /Read calibration/);
  assert.throws(() => scenario({ overrides: { [field]: '20', FULLNET_LOAD_PROFILE: 'soak' } }), /Read calibration/);
  assert.throws(() => scenario({ overrides: { [field]: '20', FULLNET_READ_OPEN_RAMP_SECONDS: '5' } }), /Read calibration/);
  assert.throws(() => scenario({ overrides: { [field]: '121' } }), /Read calibration/);
});

test('soak replaces the cached credential and keeps credential traffic out of read budgets', () => {
  const alternateIdentity = { ...identityPayload, id: 'd402cacb-22c4-465e-8ba0-34e9550ce652' };
  let responseIdentity = identityPayload;
  let calls = 0;
  const managed = {
    FULLNET_LOAD_PROFILE: 'soak',
    FULLNET_READ_SOAK_CREDENTIAL_URL: 'http://127.0.0.1:43210/read-credential',
    FULLNET_READ_SOAK_CREDENTIAL_KEY: 'a'.repeat(64),
  };
  const subject = scenario({ token: '', json: () => responseIdentity, overrides: managed, credentialResponse: () => ({
    status: 200,
    json: () => {
      const first = calls++ === 0;
      return { userId: first ? identityPayload.id : alternateIdentity.id,
        accessToken: first ? 'initial-token' : 'replacement-token',
        expiresAtMs: 1796260680500, renewAfterMs: first ? 1796260560500 : 1796260650500 };
    },
  }) });
  const initial = subject.setup();
  subject.run(initial);
  subject.advance(61_000);
  responseIdentity = alternateIdentity;
  subject.run(initial);
  assert.deepEqual(subject.errors, [false, false]);
  assert.deepEqual(subject.requests.map(request => request.headers.Authorization), [
    `Bearer ${managed.FULLNET_READ_SOAK_CREDENTIAL_KEY}`, 'Bearer initial-token',
    `Bearer ${managed.FULLNET_READ_SOAK_CREDENTIAL_KEY}`, 'Bearer replacement-token',
  ]);
  assert.deepEqual(Object.keys(subject.options.thresholds), [
    'http_req_failed{name:read-heavy-request}', 'http_req_duration{name:read-heavy-request}',
    'fullnet_http_error_rate', 'dropped_iterations', 'http_reqs{name:read-heavy-request}',
  ]);
  assert.equal(subject.options.scenarios.open_loop.duration, '4h');
  const lateArrival = scenario({ token: '', json: () => alternateIdentity, overrides: managed, credentialResponse: () => ({
    status: 200,
    json: () => ({ userId: alternateIdentity.id, accessToken: 'replacement-token',
      expiresAtMs: 1796260680500, renewAfterMs: 1796260650500 }),
  }) });
  lateArrival.advance(61_000);
  lateArrival.run(initial);
  assert.equal(lateArrival.requests[1].headers.Authorization, 'Bearer replacement-token');
  assert.deepEqual(lateArrival.errors, [false]);
  assert.throws(() => scenario({ overrides: managed }), /Supply either/);
  assert.throws(() => scenario({ token: '', overrides: { ...managed, FULLNET_LOAD_PROFILE: '2k' } }), /local runner endpoint/);
  assert.throws(() => scenario({ token: '', overrides: managed, credentialResponse: () => ({ status: 503 }) }).setup(),
    /credential could not be obtained/);
});

test('read-heavy rejects transport failures, invalid status codes and unrelated payloads', () => {
  for (const status of [0, 302, 401, 403, 404, 429, 500]) {
    const subject = scenario({ status });
    subject.run();
    assert.deepEqual(subject.errors, [true], `status ${status} must fail`);
  }
  for (const json of [() => null, () => ({}), () => { throw new SyntaxError('HTML response'); }]) {
    const subject = scenario({ json });
    subject.run();
    assert.deepEqual(subject.errors, [true]);
  }
});

test('read-heavy reuses only byte-identical valid bodies for the same expected user', () => {
  const first = JSON.stringify(identityPayload);
  const wrongPermissions = JSON.stringify({ ...identityPayload, permissions: null });
  let raw = first;
  let parsed = 0;
  const subject = scenario({
    token: '',
    body: () => raw,
    json: () => { parsed++; return JSON.parse(raw); },
    overrides: { FULLNET_READ_ACCOUNTS_JSON: JSON.stringify([
      { userId: identityPayload.id, bearerToken: 'first-fixture-token' },
      { userId: 'd402cacb-22c4-465e-8ba0-34e9550ce652', bearerToken: 'second-fixture-token' },
    ]) },
  });
  subject.run(); // 第一个账号建立成功校验记录。
  subject.run(); // 内容相同，但身份不匹配。
  subject.run(); // 第一个账号可复用成功记录。
  raw = wrongPermissions;
  subject.run();
  subject.run(); // 响应内容改变后，原账号同样需要重新校验。
  assert.deepEqual(subject.errors, [false, true, false, true, true]);
  assert.equal(parsed, 4);
});

test('read-heavy keeps absent application evidence and k6 scheduling counts distinct', () => {
  const subject = scenario({ status: 0 });
  assert.deepEqual(Array.from(subject.options.thresholds.dropped_iterations), ['count==0']);
  assert.equal(scenario({ model: 'closed_loop' }).options.thresholds.dropped_iterations, undefined);
  subject.run();
  assert.deepEqual(subject.fakeActive, []);
  assert.deepEqual(subject.fakeDropped, []);

  const summary = JSON.parse(subject.handleSummary({ metrics: { dropped_iterations: { values: { count: 3 } } } }).stdout);
  assert.equal(summary.actualActiveRequests, null);
  assert.equal(summary.droppedIterations, 3);
  assert.equal(summary.evidenceStatus, 'Incomplete');
  assert.equal(summary.capacityStatus, 'Capacity-not-verified');
  assert.equal(JSON.parse(subject.handleSummary({ metrics: {} }).stdout).droppedIterations, null);
});

test('read-heavy target mode rejects VU ceilings below the target in both models', () => {
  for (const model of ['closed_loop', 'open_loop']) {
    assert.throws(() => scenario({ model, overrides: { FULLNET_READ_REQUIRE_TARGET: '1' } }), /cannot support the 2000/);
    assert.doesNotThrow(() => scenario({ model }).setup());
  }
  assert.throws(() => scenario({ overrides: { FULLNET_READ_REQUIRE_TARGET: 'true' } }), /must be 0 or 1/);
});

test('read-heavy applies calibrated counts and preserves the measured-evidence boundary', () => {
  const closed = scenario({
    model: 'closed_loop',
    overrides: { FULLNET_READ_REQUIRE_TARGET: '1', FULLNET_READ_CLOSED_VUS: '2300' },
  });
  closed.setup();
  assert.equal(closed.options.scenarios.closed_loop.vus, 2300);

  const open = scenario({
    overrides: {
      FULLNET_READ_REQUIRE_TARGET: '1',
      FULLNET_READ_OPEN_RATE: '5000',
      FULLNET_READ_OPEN_PREALLOCATED_VUS: '2000',
      FULLNET_READ_OPEN_MAX_VUS: '2400',
    },
  });
  open.setup();
  const summary = JSON.parse(open.handleSummary({ metrics: {} }).stdout);
  assert.deepEqual(summary.generatorPlan, {
    requireTarget: true, executor: 'constant-arrival-rate', rate: 5000, timeUnit: '1s',
    preAllocatedVUs: 2000, maxVUs: 2400, duration: '10m',
  });
  assert.equal(summary.actualActiveRequests, null);
  assert.equal(summary.capacityStatus, 'Capacity-not-verified');
});

test('read-heavy rejects invalid integers and inverted VU ranges', () => {
  for (const value of ['', '0', '-1', '1.5', '1e3', '2147483648']) {
    assert.throws(() => scenario({ overrides: { FULLNET_READ_OPEN_RATE: value } }), /positive 32-bit integer/);
  }
  assert.throws(
    () => scenario({ overrides: { FULLNET_READ_OPEN_PREALLOCATED_VUS: '4', FULLNET_READ_OPEN_MAX_VUS: '3' } }),
    /must not exceed/,
  );
});

test('read-heavy target mode aborts an overridden effective scenario before any HTTP request', () => {
  const subject = scenario({
    model: 'closed_loop',
    overrides: { FULLNET_READ_REQUIRE_TARGET: '1', FULLNET_READ_CLOSED_VUS: '2000' },
    effectiveScenarios: { default: { executor: 'constant-vus', vus: 1 } },
  });
  assert.throws(() => subject.setup(), /Effective k6 scenario/);
  // k6 支持跳过 setup，场景首个迭代仍必须执行同一检查。
  assert.throws(() => subject.run(), /Effective k6 scenario/);
  assert.equal(subject.requests.length, 0);
});

test('open-loop ramp keeps the complete plateau and tags requests at its boundary', () => {
  const overrides = {
    FULLNET_READ_OPEN_RATE: '12800',
    FULLNET_READ_OPEN_PREALLOCATED_VUS: '3400',
    FULLNET_READ_OPEN_MAX_VUS: '3400',
    FULLNET_READ_OPEN_RAMP_SECONDS: '25',
    FULLNET_READ_REQUIRE_TARGET: '1',
  };
  const subject = scenario({ overrides });
  const expected = subject.options.scenarios.open_loop;
  assert.equal(expected.executor, 'ramping-arrival-rate');
  assert.equal(expected.startRate, 100);
  assert.equal(JSON.stringify(expected.stages), JSON.stringify([
    { duration: '25s', target: 12800 }, { duration: '10m', target: 12800 },
  ]));
  const verified = subject.setup();
  subject.advance(24999);
  subject.run(verified);
  subject.advance(1);
  subject.run(verified);
  assert.deepEqual(subject.requests.map(request => request.tags.phase), ['ramp', 'steady']);
  assert.throws(() => scenario({ model: 'closed_loop', overrides }), /requires open_loop/);
  const modified = {
    ...expected,
    stages: [expected.stages[0], { duration: '9m', target: 12800 }],
  };
  assert.throws(() => scenario({ overrides, effectiveScenarios: { open_loop: modified } }).setup(),
    /Effective k6 scenario/);
});

test('read-heavy captures the k6 scenario start only when writing the runner summary', () => {
  const manual = scenario();
  manual.run();
  assert.deepEqual(manual.clock, []);

  const subject = scenario({ overrides: { FULLNET_READ_SUMMARY_FILE: 'runner-summary.json' } });
  subject.run();
  subject.run();
  assert.deepEqual(subject.clock, [1796260500500]);
  const metric = { fullnet_read_scenario_start_unix_ms: { values: { min: subject.clock[0], max: subject.clock[0] } } };
  const output = subject.handleSummary({ metrics: metric });
  assert.deepEqual(Object.keys(output), ['runner-summary.json']);
  assert.equal(JSON.parse(output['runner-summary.json']).scenarioStartedAtMs, subject.clock[0]);
  metric.fullnet_read_scenario_start_unix_ms.values.max += 1;
  assert.equal(JSON.parse(subject.handleSummary({ metrics: metric })['runner-summary.json']).scenarioStartedAtMs, null);
});

test('multi-account read-heavy distributes requests and rejects an identity mismatch', () => {
  const second = 'fbe8ca9e-0104-46a9-8c09-e2b6d33cc4d3';
  const accounts = [
    { userId: identityPayload.id, bearerToken: 'a-synthetic-token' },
    { userId: second.toUpperCase(), bearerToken: 'b-synthetic-token' },
  ];
  const subject = scenario({
    token: '',
    overrides: { FULLNET_READ_ACCOUNTS_JSON: JSON.stringify(accounts) },
    json: () => identityPayload,
  });
  subject.setup();
  for (let i = 0; i < 3; i++) subject.run();
  assert.deepEqual(subject.requests.map(request => request.headers.Authorization),
    ['Bearer a-synthetic-token', 'Bearer b-synthetic-token', 'Bearer a-synthetic-token']);
  assert.deepEqual(subject.errors, [false, true, false]);
  const output = subject.handleSummary({ metrics: {} }).stdout;
  assert.equal(JSON.parse(output).accountCount, 2);
  for (const account of accounts) {
    assert.ok(!output.includes(account.bearerToken));
    assert.ok(!output.includes(account.userId));
  }
  assert.ok(subject.requests.every(request => !Object.keys(request.tags).some(key => /account|user|token/i.test(key))));
});

test('multi-account read-heavy fails closed on malformed, repeated or ambiguous credentials', () => {
  const account = { userId: identityPayload.id, bearerToken: 'sample-token' };
  for (const invalid of [
    '[invalid credential',
    '[]',
    '[null]',
    JSON.stringify([{ ...account, bearerToken: 'one\r\ntwo' }]),
    JSON.stringify([account, { ...account, userId: account.userId.toUpperCase(), bearerToken: 'different-token' }]),
    JSON.stringify([account, { ...account, userId: 'fbe8ca9e-0104-46a9-8c09-e2b6d33cc4d3' }]),
  ]) {
    assert.throws(() => scenario({ token: '', overrides: { FULLNET_READ_ACCOUNTS_JSON: invalid } }),
      /FULLNET_READ_ACCOUNTS_JSON|Every read-heavy|distinct/);
  }
  assert.throws(() => scenario({ overrides: { FULLNET_READ_ACCOUNTS_JSON: JSON.stringify([account]) } }), /Supply either/);
});

test('the local account file shares account validation and leaves credentials out of the summary', () => {
  const pathname = 'C:/temporary fixture/read-accounts.json';
  const account = { userId: identityPayload.id, bearerToken: 'file-fixture-token' };
  const overrides = { FULLNET_READ_ACCOUNTS_FILE: pathname };
  const files = new Map([[pathname, '\uFEFF' + JSON.stringify([account])]]);
  const subject = scenario({ token: '', overrides, accountFiles: files });
  subject.setup();
  subject.run();
  assert.equal(subject.requests[0].headers.Authorization, `Bearer ${account.bearerToken}`);
  assert.deepEqual(subject.errors, [false]);
  const summary = subject.handleSummary({ metrics: {} }).stdout;
  assert.equal(JSON.parse(summary).accountCount, 1);
  for (const privateValue of [pathname, account.bearerToken, account.userId]) assert.ok(!summary.includes(privateValue));

  assert.throws(() => scenario({ token: '', overrides }), {
    message: 'Unable to read FULLNET_READ_ACCOUNTS_FILE',
  });
  files.set(pathname, 'malformed-private-data');
  assert.throws(() => scenario({ token: '', overrides, accountFiles: files }), {
    message: 'FULLNET_READ_ACCOUNTS_FILE must contain a JSON account array',
  });
  files.set(pathname, JSON.stringify([account, account]));
  assert.throws(() => scenario({ token: '', overrides, accountFiles: files }), /distinct/);
  assert.throws(() => scenario({ overrides }), /Supply either/);
  assert.throws(() => scenario({
    token: '', overrides: { ...overrides, FULLNET_READ_ACCOUNTS_JSON: JSON.stringify([account]) },
  }), /Supply either/);
});

test('each rejected read has one bounded failure category, with no arbitrary server data', () => {
  for (const [status, kind, code, headers] of [
    [0, 'transport'], [200, 'invalid_payload'], [401, 'unauthorized'], [403, 'forbidden'],
    [408, 'timeout'], [504, 'timeout'], [429, 'limited_with_retry', undefined, { 'Retry-After': '1' }],
    [429, 'limited_without_retry'], [503, 'database_capacity', 'common.database.capacity_exhausted'],
    [503, 'dependency_unavailable', 'common.dependency.unavailable'], [503, 'unavailable', 'uncontrolled-value'],
    [503, 'unavailable'], [500, 'server_error'], [302, 'other_http'],
  ]) {
    const app = scenario({ status, headers, body: () => 'fixture', json: () => {
      if (!code) throw new Error('uncontrolled-value');
      return { code };
    } });
    app.run();
    const output = app.handleSummary({ metrics: app.counters }).stdout;
    const { failureCounts } = JSON.parse(output);
    assert.equal(failureCounts['steady_' + kind], 1);
    assert.equal(Object.values(failureCounts).reduce((sum, value) => sum + value, 0), 1);
    assert.deepEqual(app.errors, [true]);
    assert.ok(!output.includes('uncontrolled-value'));
  }
});

test('ramp failures are isolated and successful reads add no failure counters', () => {
  const app = scenario({ status: 500, overrides: { FULLNET_READ_OPEN_RAMP_SECONDS: '5' } });
  app.run();
  app.advance(5001);
  app.run();
  const result = JSON.parse(app.handleSummary({ metrics: app.counters }).stdout);
  assert.equal(result.failureCounts.ramp_server_error, 1);
  assert.equal(result.failureCounts.steady_server_error, 1);
  const success = scenario();
  success.run();
  assert.deepEqual(success.counters, {});
});
