import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { once } from 'node:events';
import { createServer } from 'node:http';
import { assessGenerator } from '../../eng/load/run-read-capacity.mjs';
import { readThresholds } from '../../eng/load/k6/lib/read-plan.mjs';
import { startReadSoakCredentials } from '../../eng/load/read-soak-credentials.mjs';

const profile = JSON.parse(readFileSync(new URL('../../eng/load/profiles/2k.json', import.meta.url), 'utf8'));
const spec = { profile: '2k', provider: 'SqlServer', model: 'open_loop' };
const start = Date.parse('2026-12-03T01:00:00Z');
const execution = { exitCode: 0, launchedAtMs: start - 100, finishedAtMs: start + 600_200 };

function summary() {
  const rules = { ...profile.thresholds, dropped_iterations: ['count==0'] };
  const metrics = Object.fromEntries(Object.entries(rules).map(([metric, thresholds]) => [
    metric, { thresholds: Object.fromEntries(thresholds.map(rule => [rule, { ok: true }])) },
  ]));
  metrics.http_reqs = { values: { count: 8000 } };
  return {
    ...spec, scenario: 'read-heavy', targetInFlight: 2000,
    generatorPlan: { requireTarget: true, duration: profile.phases.steady },
    scenarioStartedAtMs: start, droppedIterations: 0, metrics,
  };
}

test('a calibration marker prevents reuse as formal capacity evidence', () => {
  const candidate = summary();
  candidate.generatorPlan.calibrationSeconds = 20;
  assert.equal(assessGenerator(candidate, execution, spec, profile).result, 'Incomplete');
});

test('the integrated runner derives the exact steady window from the k6 scenario clock', () => {
  assert.deepEqual(assessGenerator(summary(), execution, spec, profile), {
    result: 'LoadBudgetsMet',
    startUtc: '2026-12-03T01:00:00.000Z',
    endUtc: '2026-12-03T01:10:00.000Z',
  });
  for (const stopped of [
    { ...execution, finishedAtMs: start + 599_999 },
    { ...execution, launchedAtMs: start + 1 },
    { ...execution, launchedAtMs: undefined },
    { ...execution, finishedAtMs: String(start + 600_200) },
  ]) {
    assert.equal(assessGenerator(summary(), stopped, spec, profile).result, 'Incomplete');
  }
});

test('a ramp preserves the complete steady window and its independent budgets', () => {
  const ramped = summary();
  ramped.generatorPlan.rampSeconds = 25;
  const completed = { ...execution, finishedAtMs: execution.finishedAtMs + 25_000 };
  assert.equal(assessGenerator(ramped, completed, spec, profile).result, 'Incomplete');

  for (const name of Object.keys(profile.thresholds)) {
    ramped.metrics[`${name}{phase:steady}`] = structuredClone(ramped.metrics[name]);
  }
  ramped.metrics['http_reqs{phase:steady}'] = {
    values: { count: 7_000 }, thresholds: { 'count>0': { ok: true } },
  };
  assert.deepEqual(assessGenerator(ramped, completed, spec, profile), {
    result: 'LoadBudgetsMet',
    startUtc: '2026-12-03T01:00:25.000Z',
    endUtc: '2026-12-03T01:10:25.000Z',
  });
  assert.equal(assessGenerator(ramped, execution, spec, profile).result, 'Incomplete');

  ramped.metrics['http_reqs{phase:steady}'].values.count = 8_001;
  assert.equal(assessGenerator(ramped, completed, spec, profile).result, 'Incomplete');
  ramped.metrics['http_reqs{phase:steady}'].values.count = 7_000;
  ramped.metrics['http_req_duration{phase:steady}'].thresholds['p(99)<1000'].ok = false;
  assert.equal(assessGenerator(ramped, completed, spec, profile).result, 'Incomplete');
});

test('the managed soak verdict requires an actual renewal and request-specific budgets', () => {
  const soakProfile = JSON.parse(readFileSync(new URL('../../eng/load/profiles/soak.json', import.meta.url), 'utf8'));
  const soakSpec = { ...spec, profile: 'soak' };
  const rules = readThresholds(soakProfile, spec.model, 0, true);
  const managed = { ...summary(), profile: 'soak', accountCount: 2,
    generatorPlan: { requireTarget: true, duration: '4h', managedCredentials: true },
    metrics: Object.fromEntries(Object.entries(rules).map(([metric, thresholds]) =>
      [metric, { values: { count: 1000 }, thresholds: Object.fromEntries(thresholds.map(rule => [rule, { ok: true }])) }])),
  };
  managed.metrics.http_reqs = { values: { count: 1010 } };
  const finished = { ...execution, finishedAtMs: start + 4 * 60 * 60 * 1000 + 200, credentialIssuances: 2 };
  assert.equal(assessGenerator(managed, finished, soakSpec, soakProfile).result, 'LoadBudgetsMet');
  assert.equal(assessGenerator(managed, { ...finished, credentialIssuances: 1 }, soakSpec, soakProfile).result, 'Incomplete');
  delete managed.metrics['http_reqs{name:read-heavy-request}'];
  assert.equal(assessGenerator(managed, finished, soakSpec, soakProfile).result, 'Incomplete');
});

test('soak credential endpoint serializes concurrent reissue and alternates independent accounts', async (t) => {
  let now = start;
  t.mock.method(Date, 'now', () => now);
  const accounts = [
    { username: 'soak-one', password: 'fixture-one', userId: 'd402cacb-22c4-465e-8ba0-34e9550ce651' },
    { username: 'soak-two', password: 'fixture-two', userId: 'd402cacb-22c4-465e-8ba0-34e9550ce652' },
  ];
  const requests = [];
  const api = createServer(async (request, response) => {
    const chunks = [];
    for await (const chunk of request) chunks.push(chunk);
    requests.push({ path: request.url, origin: request.headers.origin, body: JSON.parse(Buffer.concat(chunks)) });
    response.setHeader('Content-Type', 'application/json');
    response.end(JSON.stringify({ accessToken: `fixture-token-${requests.length}`, expiresAtUtc: new Date(now + 60_000) }));
  }).listen(0, '127.0.0.1');
  await once(api, 'listening');
  t.after(() => new Promise(resolve => api.close(resolve)));
  const baseUrl = `http://127.0.0.1:${api.address().port}`;
  await assert.rejects(startReadSoakCredentials('http://example.com', JSON.stringify(accounts)), /local API origin/);
  await assert.rejects(startReadSoakCredentials(baseUrl, JSON.stringify([accounts[0], accounts[0]])), /distinct identities/);
  const credentials = await startReadSoakCredentials(baseUrl, JSON.stringify(accounts));
  t.after(() => credentials.close());
  const read = () => fetch(credentials.url, { headers: { Authorization: `Bearer ${credentials.key}` } }).then(res => res.json());
  assert.equal((await fetch(credentials.url)).status, 404);
  assert.equal((await read()).accessToken, 'fixture-token-1');
  now += 42_001;
  const renewed = await Promise.all(Array.from({ length: 12 }, read));
  assert.ok(renewed.every(credential => credential.userId === accounts[1].userId && credential.accessToken === 'fixture-token-2'));
  assert.equal(credentials.issuances, 2);
  assert.deepEqual(requests.map(request => request.body.username), accounts.map(account => account.username));
  assert.ok(requests.every(request => request.path === '/api/v1/auth/login' && request.origin === baseUrl));
});

test('the CLI reuses the k6 steady window for an offline span verdict', (t) => {
  const scratch = mkdtempSync(path.join(tmpdir(), 'fullnet-capacity-span-replay-'));
  t.after(() => rmSync(scratch, { recursive: true, force: true }));
  const runner = fileURLToPath(new URL('../../eng/load/run-read-capacity.mjs', import.meta.url));
  const manifest = {
    ...spec,
    baseUrl: 'http://127.0.0.1:8080', urlScheme: 'http', apiInstances: ['first', 'second'],
    clockUncertaintyMs: { first: 1, second: 1 }, clockEvidence: 'fixture clock record',
    startUtc: '2026-12-02T00:00:00Z', endUtc: '2026-12-02T00:01:00Z',
  };
  const write = (name, value) => writeFileSync(path.join(scratch, name), JSON.stringify(value) + '\n');
  write('manifest.json', manifest);

  // 使用 Node 模拟进程级 k6 输出，覆盖摘要文件与 CLI 之间的契约。
  writeFileSync(path.join(scratch, 'run'), `const { writeFileSync } = require('node:fs');
const summary = ${JSON.stringify(summary())};
summary.scenarioStartedAtMs = Date.now() - 600000;
writeFileSync(process.env.FULLNET_READ_SUMMARY_FILE, JSON.stringify(summary));
`);
  const invoke = (...args) => {
    const child = spawnSync(process.execPath, [runner, 'manifest.json', ...args], {
      cwd: scratch, encoding: 'utf8', timeout: 10_000, windowsHide: true,
      env: { ...process.env, FULLNET_K6_EXE: process.execPath, FULLNET_READ_BEARER_TOKEN: 'fixture' },
    });
    assert.ifError(child.error);
    return { status: child.status, report: JSON.parse(child.stdout) };
  };

  // 重放使用完整的 2K profile 和固定时钟，无需在单测中等待十分钟。
  const fixture = invoke('--k6-only');
  assert.equal(fixture.status, 2);
  assert.match(fixture.report.reason, /full steady window/);
  assert.equal(fixture.report.application, undefined);
  const saved = { ...fixture.report, k6: { ...execution, summary: summary() } };
  write('k6.json', saved);

  const attribute = (key, stringValue) => ({ key, value: { stringValue } });
  const nanos = (offsetMs) => (BigInt(start + offsetMs) * 1_000_000n).toString();
  const batch = (perInstance, offsetMs = 200) => ({
    resourceSpans: manifest.apiInstances.map((id, index) => ({
      resource: { attributes: [attribute('service.name', 'Full.NET.Host.Api'), attribute('service.instance.id', id)] },
      scopeSpans: [{
        scope: { name: 'Microsoft.AspNetCore' },
        spans: Array.from({ length: perInstance }, (_, ordinal) => ({
          kind: 2,
          traceId: (index * perInstance + ordinal + 1).toString(16).padStart(32, '0'), spanId: 'abcdef0000000001',
          startTimeUnixNano: nanos(offsetMs), endTimeUnixNano: nanos(offsetMs + 10),
          attributes: [attribute('http.route', '/api/v1/me'), attribute('http.request.method', 'GET'),
            attribute('url.scheme', 'http'), { key: 'http.response.status_code', value: { intValue: 200 } }],
        })),
      }],
    })),
  });
  const replay = () => invoke('--replay-spans', 'k6.json', 'reads.ndjson');
  write('reads.ndjson', batch(1000));
  const passed = replay();
  assert.equal(passed.status, 0);
  assert.equal(passed.report.result, 'SpanTargetAndLoadBudgetsMet');
  assert.equal(passed.report.evidenceLevel, 'SpanPeak');
  assert.equal(passed.report.capacityStatus, 'Capacity-not-verified');
  assert.equal(passed.report.application.lowerBound, 2000);
  assert.equal(passed.report.application.startUtc, new Date(start).toISOString());
  assert.equal(passed.report.application.totalAtTargetNs, '8000000');
  assert.equal(passed.report.application.longestAtTargetNs, '8000000');

  write('manifest.json', { ...manifest, minimumContinuousTargetMs: 8 });
  const durationMet = replay();
  assert.equal(durationMet.status, 0);
  assert.equal(durationMet.report.application.minimumContinuousTargetMs, 8);
  assert.equal(durationMet.report.evidenceLevel, 'ContinuousWindow');
  write('k6.json', { ...saved, minimumContinuousTargetMs: 9 });
  const relaxed = replay();
  assert.equal(relaxed.status, 2);
  assert.equal(relaxed.report.evidenceLevel, 'Unverified');
  assert.match(relaxed.report.reason, /cannot relax/);
  write('k6.json', saved);
  write('manifest.json', { ...manifest, minimumContinuousTargetMs: 9 });
  const burstOnly = replay();
  assert.equal(burstOnly.status, 1);
  assert.equal(burstOnly.report.result, 'ContinuousTargetNotProven');
  assert.equal(burstOnly.report.evidenceLevel, 'Unverified');
  assert.equal(burstOnly.report.application.lowerBound, 2000);

  const prometheus = invoke('http://127.0.0.1:9090');
  assert.equal(prometheus.status, 2);
  assert.match(prometheus.report.reason, /Use --replay-spans/);
  assert.equal(prometheus.report.k6, undefined);

  const spanCli = fileURLToPath(new URL('../../eng/load/read-span-in-flight.mjs', import.meta.url));
  const metricCli = fileURLToPath(new URL('../../eng/load/read-in-flight.mjs', import.meta.url));
  write('manifest.json', { ...manifest, startUtc: '2026-12-03T01:00:00Z', endUtc: '2026-12-03T01:10:00Z',
    minimumContinuousTargetMs: 9 });
  const standaloneSpan = spawnSync(process.execPath, [spanCli, 'manifest.json', 'reads.ndjson'], {
    cwd: scratch, encoding: 'utf8', timeout: 10_000, windowsHide: true,
  });
  assert.ifError(standaloneSpan.error);
  assert.equal(standaloneSpan.status, 1);
  assert.equal(JSON.parse(standaloneSpan.stdout).inFlightEvidence, 'ContinuousTargetNotProven');
  const standaloneMetric = spawnSync(process.execPath, [metricCli, 'manifest.json', 'http://127.0.0.1:9090'], {
    cwd: scratch, encoding: 'utf8', timeout: 10_000, windowsHide: true,
  });
  assert.ifError(standaloneMetric.error);
  assert.equal(standaloneMetric.status, 2);
  assert.match(JSON.parse(standaloneMetric.stdout).reason, /Use read-span-in-flight/);

  write('manifest.json', { ...manifest, minimumContinuousTargetMs: 600_001 });
  const invalid = invoke('--k6-only');
  assert.equal(invalid.status, 2);
  assert.match(invalid.report.reason, /within the steady window/);
  assert.equal(invalid.report.k6, undefined);

  write('manifest.json', manifest);
  write('reads.ndjson', batch(1));
  const below = replay();
  assert.equal(below.status, 1);
  assert.equal(below.report.result, 'TargetNotProven');
  assert.equal(below.report.application.totalAtTargetNs, '0');
  write('reads.ndjson', batch(1, -300));
  assert.equal(replay().report.result, 'Incomplete');

  saved.k6.summary.metrics.http_reqs.values.count = 1;
  write('k6.json', saved);
  write('reads.ndjson', batch(1));
  const extra = replay();
  assert.equal(extra.status, 2);
  assert.match(extra.report.reason, /span count exceeds/);
  assert.equal(extra.report.application, undefined);

  write('manifest.json', { ...manifest, apiInstances: ['first', 'different'] });
  const mismatch = replay();
  assert.equal(mismatch.status, 2);
  assert.match(mismatch.report.reason, /does not match/);

  write('manifest.json', manifest);
  write('k6.json', { ...saved, k6: { ...saved.k6, exitCode: 99 } });
  const budget = invoke('--replay-spans', 'k6.json', 'missing.ndjson');
  assert.equal(budget.status, 1);
  assert.equal(budget.report.result, 'LoadBudgetFailed');
  assert.equal(budget.report.application, undefined);
});

test('the integrated runner rejects mismatched plans, missing timing and invalid exits', () => {
  for (const bad of [
    { provider: 'MySql' },
    { model: 'closed_loop' },
    { profile: 'soak' },
    { generatorPlan: { requireTarget: true, duration: '2s' } },
    { scenarioStartedAtMs: null },
  ]) {
    assert.equal(assessGenerator({ ...summary(), ...bad }, execution, spec, profile).result, 'Incomplete');
  }
  assert.equal(assessGenerator(null, { ...execution, exitCode: 107 }, spec, profile).result, 'Incomplete');
  assert.equal(assessGenerator(null, { ...execution, exitCode: 99 }, spec, profile).result, 'LoadBudgetFailed');
});

test('missing or failed thresholds and nonzero drops cannot proceed to application evidence', () => {
  const noHttp = summary();
  noHttp.metrics.http_reqs.values.count = 0;
  const unverified = summary();
  delete unverified.metrics.http_req_duration.thresholds['p(99)<1000'];
  const failed = summary();
  failed.metrics.fullnet_http_error_rate.thresholds['rate<0.01'].ok = false;
  const dropped = { ...summary(), droppedIterations: 1 };
  for (const bad of [noHttp, unverified, failed, dropped]) {
    assert.equal(assessGenerator(bad, execution, spec, profile).result, 'Incomplete');
  }
});
