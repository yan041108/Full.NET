import assert from 'node:assert/strict';
import test from 'node:test';
import { checkReadSpans } from '../../eng/load/read-span-in-flight.mjs';

const manifest = {
  profile: '2k', provider: 'SqlServer', model: 'open_loop', urlScheme: 'http',
  startUtc: '2026-12-03T00:00:00Z', endUtc: '2026-12-03T00:00:01Z',
  apiInstances: ['one', 'two'], clockUncertaintyMs: { one: 2, two: 3 }, clockEvidence: 'fixture clock record',
};
const epoch = BigInt(Date.parse(manifest.startUtc)) * 1_000_000n;
const at = ms => (epoch + BigInt(ms) * 1_000_000n).toString();
const stringTag = (key, stringValue) => ({ key, value: { stringValue } });

function record(instance, first, last, ordinal, route = '/api/v1/me', status = '200') {
  return {
    resourceSpans: [{
      resource: { attributes: [stringTag('service.name', 'Full.NET.Host.Api'), stringTag('service.instance.id', instance)] },
      scopeSpans: [{ scope: { name: 'Microsoft.AspNetCore' }, spans: [{
        kind: 2,
        traceId: ordinal.toString(16).padStart(32, '0'), spanId: 'abcd000000000001',
        startTimeUnixNano: at(first), endTimeUnixNano: at(last),
        attributes: [stringTag('http.route', route), stringTag('http.request.method', 'GET'), stringTag('url.scheme', 'http'),
          { key: 'http.response.status_code', value: { intValue: status } }],
      }] }],
    }],
  };
}

test('cross-replica request intervals provide a lower bound without matching export times', async () => {
  const result = await checkReadSpans(manifest, 2, [record('one', 35, 75, 1), record('two', 41, 81, 2)]);
  assert.equal(result.lowerBound, 2);
  assert.equal(result.peakAtUnixNano, at(44));
  assert.equal(result.totalAtTargetNs, '29000000');
  assert.equal(result.longestAtTargetNs, '29000000');
  assert.equal(result.inFlightEvidence, 'TargetProven');
  assert.equal(result.capacityStatus, 'Capacity-not-verified');
});

test('PostgreSQL and Oracle span evidence cannot be supplied by a different provider', async () => {
  for (const provider of ['PostgreSql', 'Oracle']) {
    const run = { ...manifest, provider };
    const first = record('one', 35, 75, 1);
    const second = record('two', 41, 81, 2);
    await assert.rejects(checkReadSpans(run, 2, [first, second]), /database.provider/);
    first.resourceSpans[0].resource.attributes.push(stringTag('database.provider', provider));
    second.resourceSpans[0].resource.attributes.push(stringTag('database.provider', provider));
    assert.equal((await checkReadSpans(run, 2, [first, second])).inFlightEvidence, 'TargetProven');
    second.resourceSpans[0].resource.attributes.at(-1).value.stringValue = 'SqlServer';
    await assert.rejects(checkReadSpans(run, 2, [first, second]), /database.provider/);
  }
});

test('target duration combines exact handoffs, excludes gaps and clips the steady window', async () => {
  const run = {
    ...manifest, endUtc: '2026-12-03T00:00:00.200Z', clockUncertaintyMs: { one: 0, two: 0 },
  };
  const spans = [
    record('one', 150, 215, 1), record('one', -5, 100, 2), record('two', -10, 210, 3),
    record('one', 100, 140, 4), record('two', 120, 125, 5),
  ];
  const passes = await checkReadSpans({ ...run, minimumContinuousTargetMs: 140 }, 2, spans);
  assert.equal(passes.lowerBound, 3);
  assert.equal(passes.totalAtTargetNs, '190000000');
  assert.equal(passes.longestAtTargetNs, '140000000');
  assert.equal(passes.minimumContinuousTargetMs, 140);
  assert.equal(passes.inFlightEvidence, 'TargetProven');
  const fails = await checkReadSpans({ ...run, minimumContinuousTargetMs: 141 }, 2, spans);
  assert.equal(fails.inFlightEvidence, 'ContinuousTargetNotProven');
});

test('a sub-millisecond target interval is preserved in nanoseconds', async () => {
  const first = record('one', 35, 80, 1);
  first.resourceSpans[0].scopeSpans[0].spans[0].endTimeUnixNano = (BigInt(at(46)) + 1n).toString();
  const result = await checkReadSpans(manifest, 2, [first, record('two', 41, 81, 2)]);
  assert.equal(result.totalAtTargetNs, '1');
  assert.equal(result.longestAtTargetNs, '1');
  assert.equal(result.inFlightEvidence, 'TargetProven');
});

test('clocks and touching half-open intervals cannot inflate the lower bound', async () => {
  const result = await checkReadSpans(manifest, 2, [record('one', 21, 47, 1), record('two', 42, 70, 2)]);
  assert.equal(result.lowerBound, 1);
  assert.equal(result.totalAtTargetNs, '0');
  assert.equal(result.longestAtTargetNs, '0');
  assert.equal(result.inFlightEvidence, 'TargetNotProven');
  const collapsed = await checkReadSpans(manifest, 2, [record('one', 21, 25, 1), record('two', 42, 48, 2)]);
  assert.equal(collapsed.lowerBound, 0);
  assert.equal(collapsed.retainedIntervals, 0);
  assert.equal(collapsed.totalAtTargetNs, '0');
});

test('read spans are clipped to the run and deduplicated by their OTLP identities', async () => {
  const one = record('one', -20, 20, 1);
  const two = record('two', -15, 25, 2);
  const result = await checkReadSpans(manifest, 3, [one, one, two, record('two', 1001, 1100, 3)]);
  assert.deepEqual(result.successfulSpansByInstance, { one: 1, two: 1 });
  assert.equal(result.lowerBound, 2);
  assert.equal(result.peakAtUnixNano, at(0));
  await assert.rejects(checkReadSpans(manifest, 1, [one, record('one', -20, 21, 1)]), /Conflicting copies/);
});

test('failed and unrelated HTTP spans do not count and unknown matching instances are rejected', async () => {
  const one = record('one', 21, 41, 1);
  const telemetry = [one, record('two', 22, 42, 2, '/health/ready'), record('two', 23, 43, 3, '/api/v1/me', '429')];
  const result = await checkReadSpans({ ...manifest, minimumContinuousTargetMs: 10 }, 1, telemetry);
  assert.equal(result.inFlightEvidence, 'Incomplete');
  assert.equal(result.totalAtTargetNs, null);
  assert.equal(result.longestAtTargetNs, null);
  assert.deepEqual(result.successfulSpansByInstance, { one: 1, two: 0 });
  await assert.rejects(checkReadSpans(manifest, 1, [...telemetry, record('unexpected', 23, 43, 4)]), /Unexpected API instance/);
});

test('a duration gate must be a positive integer inside the steady window', async () => {
  for (const invalid of [null, 0, -1, '10', 1.1, 1001]) {
    await assert.rejects(checkReadSpans({ ...manifest, minimumContinuousTargetMs: invalid }, 1, []),
      /minimumContinuousTargetMs/);
  }
  const fullWindow = await checkReadSpans({ ...manifest, minimumContinuousTargetMs: 1000 }, 2,
    [record('one', -10, 1010, 1), record('two', -10, 1010, 2)]);
  assert.equal(fullWindow.inFlightEvidence, 'TargetProven');
});

test('clock bounds and valid OTLP timestamps are required for evidence', async () => {
  await assert.rejects(checkReadSpans(manifest, 0, []), /positive integer/);
  await assert.rejects(checkReadSpans({ ...manifest, clockEvidence: '' }, 1, []), /measured clock uncertainty/);
  await assert.rejects(checkReadSpans({ ...manifest, clockUncertaintyMs: { one: 2 } }, 1, []), /each API instance/);
  await assert.rejects(checkReadSpans(manifest, 1, [record('one', 300, 299, 1)]), /reversed interval/);
  const malformed = record('two', 10, 31, 1);
  malformed.resourceSpans[0].scopeSpans[0].spans[0].endTimeUnixNano = Number(at(31));
  await assert.rejects(checkReadSpans(manifest, 1, [malformed]), /decimal string/);
});
