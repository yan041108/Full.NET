import assert from 'node:assert/strict';
import test from 'node:test';
import { checkReadInFlight, readScope } from '../../eng/load/read-in-flight.mjs';

const manifest = {
  profile: '2k',
  provider: 'SqlServer',
  model: 'open_loop',
  startUtc: '2026-12-03T01:00:00Z',
  endUtc: '2026-12-03T01:10:00Z',
  urlScheme: 'http',
  cluster: 'capacity',
  apiInstances: ['api-one', 'api-two'],
};
const scope = readScope(manifest);
const sampleTimeMs = scope.start + 10_123;
const sampleTime = sampleTimeMs / 1000;

function series(instance, values, labels = {}) {
  return {
    metric: { __name__: 'http_server_active_requests', ...scope.labels, instance, ...labels },
    values,
  };
}

function matrix(...result) {
  return { status: 'success', data: { resultType: 'matrix', result } };
}

test('the observed peak retains the aligned sample denominator without inferring duration', () => {
  const result = checkReadInFlight(scope, 2000, matrix(
    series('api-one', [[sampleTime, '1100'], [sampleTime + 1, '1900'], [sampleTime + 4, '1200']]),
    series('api-two', [[sampleTime, '901'], [sampleTime + 4, '799']])));
  assert.equal(result.inFlightEvidence, 'TargetObserved');
  assert.equal(result.alignedTargetSamples, 1);
  assert.equal(result.alignedSampleCount, 2);
  assert.equal(result.longestAtTargetNs, undefined);
});

test('read-heavy queries the raw range vector for the exact steady window and labels', () => {
  assert.equal(scope.query,
    'http_server_active_requests{job="Full.NET.Host.Api",http_request_method="GET",url_scheme="http",cluster="capacity"}[600000ms]');
  assert.throws(() => readScope({ ...manifest, apiInstances: ['api-one', 'api-one'] }), /unique/);
  assert.throws(() => readScope({ ...manifest, profile: '../2k' }), /profile/);
  assert.throws(() => readScope({ ...manifest, startUtc: '2026-02-30T01:00:00Z' }), /ISO UTC/);
  assert.throws(() => readScope({ ...manifest, endUtc: manifest.startUtc }), /end after/);
});

test('PostgreSQL and Oracle require provider-bound raw application samples', () => {
  for (const provider of ['PostgreSql', 'Oracle']) {
    const providerScope = readScope({ ...manifest, provider });
    const samples = ['api-one', 'api-two'].map(instance => series(instance, [[sampleTime, '1001']], { database_provider: provider }));
    assert.match(providerScope.query, new RegExp(`database_provider="${provider}"`));
    assert.equal(checkReadInFlight(providerScope, 2000, matrix(...samples)).inFlightEvidence, 'TargetObserved');
    assert.equal(checkReadInFlight(providerScope, 2000, matrix(samples[0],
      series('api-two', [[sampleTime, '1001']]))).inFlightEvidence, 'Incomplete');
    assert.equal(checkReadInFlight(providerScope, 2000, matrix(samples[0], series('api-two', [[sampleTime, '1001']], {
      database_provider: provider === 'Oracle' ? 'PostgreSql' : 'Oracle',
    }))).inFlightEvidence, 'Incomplete');
  }
});

test('aligned application samples can show the target while a later outlier is kept separate', () => {
  const report = checkReadInFlight(scope, 2000, matrix(
    series('api-one', [[sampleTime, '1000'], [sampleTime + 1, '1784']]),
    series('api-two', [[sampleTime, '1000'], [sampleTime + 2, '1671']]),
  ));
  assert.equal(report.inFlightEvidence, 'TargetObserved');
  assert.equal(report.capacityStatus, 'Capacity-not-verified');
  assert.equal(report.alignedPeak.count, 2000);
  assert.equal(report.alignedSampleCount, 1);
  assert.equal(report.highestSingleInstanceSample.count, 1784);
});

test('asynchronous samples and a lower aligned result do not pass the target check', () => {
  const unaligned = checkReadInFlight(scope, 2000, matrix(
    series('api-one', [[sampleTime, '1100']]),
    series('api-two', [[(sampleTimeMs + 1) / 1000, '1500']]),
  ));
  assert.equal(unaligned.inFlightEvidence, 'Incomplete');
  assert.equal(unaligned.alignedPeak, null);
  assert.equal(unaligned.highestSingleInstanceSample.count, 1500);

  const measured = checkReadInFlight(scope, 2000, matrix(
    series('api-one', [[sampleTime, '990']]),
    series('api-two', [[sampleTime, '1009']]),
  ));
  assert.equal(measured.inFlightEvidence, 'TargetNotObserved');
  assert.equal(measured.alignedPeak.count, 1999);
});

test('a single known instance at the target needs no addition across timestamps', () => {
  const report = checkReadInFlight(scope, 2000, matrix(
    series('api-one', [[sampleTime, '2000']]),
    series('api-two', [[sampleTime + 1, '15']]),
  ));
  assert.equal(report.inFlightEvidence, 'TargetObserved');
  assert.equal(report.alignedPeak, null);
  assert.equal(report.highestSingleInstanceSample.count, 2000);
});

test('missing, unexpected, duplicate, or cross-cluster series cannot prove the target', () => {
  const one = series('api-one', [[sampleTime, '2000']]);
  const two = series('api-two', [[sampleTime, '1299']]);
  for (const response of [
    matrix(one),
    matrix(one, one, two),
    matrix(one, two, series('foreign-api', [[sampleTime, '2000']])),
    matrix(one, series('api-two', [[sampleTime, '1000']], { cluster: 'different' })),
    matrix(one, series('api-two', [[sampleTime, '1000']], { http_request_method: 'POST' })),
    { ...matrix(one, two), warnings: ['series limit'] },
  ]) {
    assert.equal(checkReadInFlight(scope, 2000, response).inFlightEvidence, 'Incomplete');
  }
});

test('only finite request counts and original sample timestamps inside the window are accepted', () => {
  const one = series('api-one', [[sampleTime, '2000']]);
  for (const values of [
    [[scope.start / 1000, '9']],
    [[scope.end / 1000 + 0.001, '9']],
    [[sampleTime + 0.0001, '9']],
    [[sampleTime, '2.5']],
    [[sampleTime, 'NaN']],
    [[sampleTime, '-1']],
    [[sampleTime, '0x64']],
    [[sampleTime, '9'], [sampleTime, '10']],
  ]) {
    assert.equal(checkReadInFlight(scope, 2000, matrix(one, series('api-two', values))).inFlightEvidence, 'Incomplete');
  }
});
