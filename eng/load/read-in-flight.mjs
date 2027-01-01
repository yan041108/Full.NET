import { readFile } from 'node:fs/promises';
import { databaseProviders, requiresDatabaseProviderLabel } from './k6/lib/providers.mjs';

const metricName = 'http_server_active_requests';
const profiles = ['2k', 'soak'];

function parseUtc(value) {
  const millis = Date.parse(value);
  if (typeof value !== 'string' || !Number.isSafeInteger(millis) ||
      new Date(millis).toISOString() !== value.replace(/(\d{2}:\d{2}:\d{2})Z$/, '$1.000Z')) {
    throw new Error('Steady-window timestamps must be ISO UTC with seconds or milliseconds.');
  }
  return millis;
}

export function readScopeConfig(manifest) {
  const { profile, provider, model, apiInstances, urlScheme, job = 'Full.NET.Host.Api', cluster } = manifest;
  if (!profiles.includes(profile) || !databaseProviders.includes(provider) ||
      !['closed_loop', 'open_loop'].includes(model) || !['http', 'https'].includes(urlScheme)) {
    throw new Error('Invalid read-heavy profile, provider, model or API URL scheme.');
  }
  const label = (value) => typeof value === 'string' && value.trim() !== '' && !/[\x00-\x1f]/u.test(value);
  if (!label(job) || (cluster !== undefined && !label(cluster)) ||
      !Array.isArray(apiInstances) || apiInstances.length === 0 || !apiInstances.every(label) ||
      new Set(apiInstances).size !== apiInstances.length) {
    throw new Error('Specify the Prometheus job and a nonempty, unique list of API instance identities.');
  }

  const labels = { job, http_request_method: 'GET', url_scheme: urlScheme };
  if (cluster !== undefined) labels.cluster = cluster;
  if (requiresDatabaseProviderLabel(provider)) labels.database_provider = provider;
  return { profile, provider, model, apiInstances, labels };
}

export function readScope(manifest) {
  const scope = readScopeConfig(manifest);
  const { startUtc, endUtc } = manifest;
  const start = parseUtc(startUtc);
  const end = parseUtc(endUtc);
  if (start >= end) throw new Error('The steady window must end after it starts.');
  const matchers = Object.entries(scope.labels).map(([name, value]) => `${name}=${JSON.stringify(value)}`);
  return {
    ...scope, startUtc, endUtc, start, end,
    query: `${metricName}{${matchers.join(',')}}[${end - start}ms]`,
  };
}

export function checkReadInFlight(scope, targetInFlight, response) {
  const result = {
    scenario: 'read-heavy',
    profile: scope.profile,
    provider: scope.provider,
    model: scope.model,
    targetInFlight,
    startUtc: scope.startUtc,
    endUtc: scope.endUtc,
    query: scope.query,
    apiInstances: scope.apiInstances,
    capacityStatus: 'Capacity-not-verified',
    inFlightEvidence: 'Incomplete',
  };
  const incomplete = (reason) => ({ ...result, reason });
  if (response?.status !== 'success' || response.data?.resultType !== 'matrix' ||
      !Array.isArray(response.data.result) || response.warnings?.length) {
    return incomplete('Expected a successful, warning-free Prometheus raw range-vector response.');
  }

  const seen = new Set();
  const byTimestamp = new Map();
  let highestSingleInstanceSample = null;
  for (const series of response.data.result) {
    const labels = series?.metric;
    const instance = labels?.instance;
    if (labels?.__name__ !== metricName || !scope.apiInstances.includes(instance) || seen.has(instance) ||
        !Object.entries(scope.labels).every(([name, value]) => labels[name] === value) ||
        !Array.isArray(series.values) || series.values.length === 0 || series.histograms !== undefined) {
      return incomplete('Missing values or an unexpected, mismatched or duplicate API series.');
    }
    seen.add(instance);
    let previous = scope.start;
    for (const sample of series.values) {
      if (!Array.isArray(sample) || sample.length !== 2) return incomplete('Malformed Prometheus sample.');
      const [seconds, encoded] = sample;
      const timestamp = Math.round(seconds * 1000);
      const value = Number(encoded);
      if (typeof seconds !== 'number' || !Number.isSafeInteger(timestamp) || seconds !== timestamp / 1000 ||
          timestamp <= previous || timestamp > scope.end ||
          typeof encoded !== 'string' || !/^\d+(?:\.\d+)?(?:e[+-]?\d+)?$/iu.test(encoded) ||
          !Number.isSafeInteger(value) || value < 0) {
        return incomplete('A sample has an invalid value, timestamp, order or steady-window boundary.');
      }
      previous = timestamp;
      const group = byTimestamp.get(timestamp) ?? { count: 0, total: 0 };
      group.count += 1;
      group.total += value;
      if (!Number.isSafeInteger(group.total)) return incomplete('An aligned sample sum is outside the valid count range.');
      byTimestamp.set(timestamp, group);
      if (highestSingleInstanceSample === null || value > highestSingleInstanceSample.count) {
        highestSingleInstanceSample = { instance, timestampUtc: new Date(timestamp).toISOString(), count: value };
      }
    }
  }
  if (seen.size !== scope.apiInstances.length) return incomplete('At least one expected API instance has no samples.');

  // Remote Write 保留的时间戳用于对齐。不同采集时间的在途数不能当作同一时刻累加。
  let alignedPeak = null;
  let alignedSampleCount = 0;
  let alignedTargetSamples = 0;
  for (const [timestamp, { count, total }] of byTimestamp) {
    if (count !== seen.size) continue;
    alignedSampleCount += 1;
    if (total >= targetInFlight) alignedTargetSamples += 1;
    if (alignedPeak === null || total > alignedPeak.count) {
      alignedPeak = { timestampUtc: new Date(timestamp).toISOString(), count: total };
    }
  }
  // 采样间隔可能不均匀，只报告对齐样本分子和分母，不将比例解释为连续时长。
  const measurement = { ...result, highestSingleInstanceSample, alignedPeak, alignedSampleCount, alignedTargetSamples };
  if (highestSingleInstanceSample.count >= targetInFlight || alignedPeak?.count >= targetInFlight) {
    return { ...measurement, inFlightEvidence: 'TargetObserved' };
  }
  if (alignedPeak === null) {
    return { ...measurement, reason: 'There is no timestamp shared by all expected API instances.' };
  }
  return { ...measurement, inFlightEvidence: 'TargetNotObserved' };
}

export function prometheusQueryEndpoint(baseUrl) {
  const url = new URL(baseUrl);
  if (!['http:', 'https:'].includes(url.protocol) || url.username || url.password || url.search || url.hash) {
    throw new Error('Use an HTTP(S) Prometheus base URL without credentials, query parameters or fragments.');
  }
  url.pathname = `${url.pathname.replace(/\/$/, '')}/api/v1/query`;
  return url;
}

export async function collectReadInFlight(scope, targetInFlight, endpoint) {
  const url = new URL(endpoint);
  url.search = new URLSearchParams({ query: scope.query, time: scope.endUtc, timeout: '20s' });
  const reply = await fetch(url, { redirect: 'error', signal: AbortSignal.timeout(30_000) });
  if (!reply.ok) throw new Error(`Prometheus returned HTTP ${reply.status}.`);
  const prometheusResponse = await reply.json();
  return { ...checkReadInFlight(scope, targetInFlight, prometheusResponse), prometheusResponse };
}

if (import.meta.main) {
  try {
    const args = process.argv.slice(2);
    if (args.length !== 2) {
      throw new Error('Usage: node eng/load/read-in-flight.mjs MANIFEST PROMETHEUS_BASE_URL');
    }
    const [manifestPath, prometheusUrl] = args;
    const manifest = JSON.parse(await readFile(manifestPath, 'utf8'));
    if (manifest.minimumContinuousTargetMs !== undefined) {
      throw new Error('Use read-span-in-flight.mjs to check minimumContinuousTargetMs.');
    }
    const scope = readScope(manifest);
    const profile = JSON.parse(await readFile(new URL(`profiles/${scope.profile}.json`, import.meta.url), 'utf8'));
    const report = await collectReadInFlight(scope, profile.targetInFlight, prometheusQueryEndpoint(prometheusUrl));
    console.log(JSON.stringify(report, null, 2));
    process.exitCode = { TargetObserved: 0, TargetNotObserved: 1, Incomplete: 2 }[report.inFlightEvidence];
  } catch (error) {
    console.log(JSON.stringify({
      capacityStatus: 'Capacity-not-verified',
      inFlightEvidence: 'Incomplete',
      reason: error.message,
    }));
    process.exitCode = 2;
  }
}
