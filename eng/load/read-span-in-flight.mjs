import { createReadStream } from 'node:fs';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { readScope } from './read-in-flight.mjs';

const nanosPerMillisecond = 1_000_000n;

function attributes(items = []) {
  const result = new Map();
  for (const attribute of items) {
    if (typeof attribute?.key !== 'string' || result.has(attribute.key)) {
      throw new Error('Invalid or duplicate OTLP attribute.');
    }
    result.set(attribute.key, attribute.value);
  }
  return result;
}

function spanTime(value) {
  if (typeof value !== 'string' || !/^[1-9]\d{0,19}$/.test(value) || BigInt(value) > 18_446_744_073_709_551_615n) {
    throw new Error('Expected an OTLP Unix nanosecond timestamp encoded as a decimal string.');
  }
  return BigInt(value);
}

export function readMinimumContinuousTargetMs(manifest, steadyWindowMs) {
  const minimum = manifest.minimumContinuousTargetMs;
  if (minimum !== undefined && (!Number.isSafeInteger(minimum) || minimum <= 0 || minimum > steadyWindowMs)) {
    throw new Error('minimumContinuousTargetMs must be a positive integer within the steady window.');
  }
  return minimum;
}

export async function checkReadSpans(manifest, targetInFlight, batches) {
  const scope = readScope(manifest);
  if (!Number.isSafeInteger(targetInFlight) || targetInFlight <= 0) {
    throw new Error('The in-flight target must be a positive integer.');
  }
  const minimumContinuousTargetMs = readMinimumContinuousTargetMs(manifest, scope.end - scope.start);
  const { clockEvidence, clockUncertaintyMs } = manifest;
  if (typeof clockEvidence !== 'string' || !clockEvidence.trim() ||
      !clockUncertaintyMs || Object.keys(clockUncertaintyMs).length !== scope.apiInstances.length ||
      !scope.apiInstances.every(id => Object.hasOwn(clockUncertaintyMs, id) &&
        Number.isSafeInteger(clockUncertaintyMs[id]) && clockUncertaintyMs[id] >= 0)) {
    throw new Error('Supply measured clock uncertainty in milliseconds for each API instance and a clock evidence reference.');
  }

  const from = BigInt(scope.start) * nanosPerMillisecond;
  const to = BigInt(scope.end) * nanosPerMillisecond;
  const spans = new Map();
  for await (const batch of batches) {
    if (!Array.isArray(batch?.resourceSpans)) throw new Error('Expected a resourceSpans array in each OTLP JSON record.');
    for (const group of batch.resourceSpans) {
      const resource = attributes(group.resource?.attributes);
      const service = resource.get('service.name')?.stringValue;
      const namespace = resource.get('service.namespace')?.stringValue;
      const job = namespace ? `${namespace}/${service}` : service;
      if (job !== scope.labels.job ||
          (scope.labels.cluster !== undefined && resource.get('cluster')?.stringValue !== scope.labels.cluster)) continue;
      const instance = resource.get('service.instance.id')?.stringValue;
      for (const source of group.scopeSpans ?? []) {
        if (source.scope?.name !== 'Microsoft.AspNetCore') continue;
        for (const span of source.spans ?? []) {
          if (span.kind !== 2) continue;
          const tags = attributes(span.attributes);
          const status = tags.get('http.response.status_code')?.intValue;
          if (tags.get('http.route')?.stringValue !== '/api/v1/me' ||
              tags.get('http.request.method')?.stringValue !== 'GET' ||
              tags.get('url.scheme')?.stringValue !== scope.labels.url_scheme ||
              (status !== '200' && status !== 200)) continue;
          const fromSpan = spanTime(span.startTimeUnixNano);
          const toSpan = spanTime(span.endTimeUnixNano);
          if (fromSpan >= toSpan) throw new Error('A read span has an empty or reversed interval.');
          if (toSpan <= from || fromSpan >= to) continue;
          if (!scope.apiInstances.includes(instance)) throw new Error('Unexpected API instance in the read span window.');
          if (scope.labels.database_provider && resource.get('database.provider')?.stringValue !== scope.provider) {
            throw new Error('Missing or mismatched database.provider on the read span resource.');
          }
          if (typeof span.traceId !== 'string' || !/^[0-9a-f]{32}$/i.test(span.traceId) || /^0+$/.test(span.traceId) ||
              typeof span.spanId !== 'string' || !/^[0-9a-f]{16}$/i.test(span.spanId) || /^0+$/.test(span.spanId)) {
            throw new Error('Invalid OTLP trace or span ID.');
          }
          const key = `${span.traceId}:${span.spanId}`.toLowerCase();
          const previous = spans.get(key);
          if (previous && (previous.instance !== instance || previous.fromSpan !== fromSpan || previous.toSpan !== toSpan)) {
            throw new Error('Conflicting copies of the same read span.');
          }
          if (!previous) spans.set(key, { instance, fromSpan, toSpan });
        }
      }
    }
  }

  const observed = new Map(scope.apiInstances.map(id => [id, 0]));
  const deltas = new Map();
  let retainedIntervals = 0;
  for (const { instance, fromSpan, toSpan } of spans.values()) {
    observed.set(instance, observed.get(instance) + 1);
    // 在时钟误差上界内，向内收缩区间后，剩余时间一定仍位于同一个真实请求内。
    const uncertainty = BigInt(clockUncertaintyMs[instance]) * nanosPerMillisecond;
    const start = fromSpan + uncertainty > from ? fromSpan + uncertainty : from;
    const end = toSpan - uncertainty < to ? toSpan - uncertainty : to;
    if (start >= end) continue;
    retainedIntervals++;
    deltas.set(start, (deltas.get(start) ?? 0) + 1);
    deltas.set(end, (deltas.get(end) ?? 0) - 1);
  }
  let inFlight = 0, lowerBound = 0, peakAtUnixNano = null;
  let atTargetSince = null, totalAtTargetNs = 0n, longestAtTargetNs = 0n;
  for (const time of [...deltas.keys()].sort((left, right) => left < right ? -1 : 1)) {
    // 同一时刻结束的请求已离开，开始的请求同时进入。一个时间戳只评估一次。
    inFlight += deltas.get(time);
    if (inFlight > lowerBound) {
      lowerBound = inFlight;
      peakAtUnixNano = time.toString();
    }
    // 区间内的在途下界保持不变。只有跌破目标才结束连续达标，等时交接不会切断区间。
    if (inFlight >= targetInFlight && atTargetSince === null) {
      atTargetSince = time;
    } else if (inFlight < targetInFlight && atTargetSince !== null) {
      const duration = time - atTargetSince;
      totalAtTargetNs += duration;
      if (duration > longestAtTargetNs) longestAtTargetNs = duration;
      atTargetSince = null;
    }
  }
  const missing = [...observed.values()].some(count => count === 0);
  let inFlightEvidence = 'TargetProven';
  if (missing) {
    inFlightEvidence = 'Incomplete';
  } else if (lowerBound < targetInFlight) {
    inFlightEvidence = 'TargetNotProven';
  } else if (minimumContinuousTargetMs !== undefined &&
      longestAtTargetNs < BigInt(minimumContinuousTargetMs) * nanosPerMillisecond) {
    // 多段短时达标不可相加满足连续时长要求。
    inFlightEvidence = 'ContinuousTargetNotProven';
  }
  return {
    scenario: 'read-heavy',
    profile: scope.profile,
    provider: scope.provider,
    model: scope.model,
    startUtc: scope.startUtc,
    endUtc: scope.endUtc,
    targetInFlight,
    successfulSpansByInstance: Object.fromEntries(observed),
    retainedIntervals,
    lowerBound,
    peakAtUnixNano,
    totalAtTargetNs: missing ? null : totalAtTargetNs.toString(),
    longestAtTargetNs: missing ? null : longestAtTargetNs.toString(),
    ...(minimumContinuousTargetMs !== undefined ? { minimumContinuousTargetMs } : {}),
    clockEvidence,
    clockUncertaintyMs,
    inFlightEvidence,
    ...(missing ? { reason: 'An expected replica has no eligible successful server spans.' } : {}),
    capacityStatus: 'Capacity-not-verified',
  };
}

export async function* readSpanRecords(file) {
  const source = createInterface({ input: createReadStream(file), crlfDelay: Infinity });
  for await (const line of source) {
    if (line.trim()) yield JSON.parse(line);
  }
}

if (import.meta.main) {
  try {
    const args = process.argv.slice(2);
    if (args.length !== 2) throw new Error('Usage: node eng/load/read-span-in-flight.mjs MANIFEST OTLP_NDJSON');
    const manifest = JSON.parse(await readFile(args[0], 'utf8'));
    const scope = readScope(manifest);
    const profile = JSON.parse(await readFile(new URL(`profiles/${scope.profile}.json`, import.meta.url), 'utf8'));
    const result = await checkReadSpans(manifest, profile.targetInFlight, readSpanRecords(args[1]));
    console.log(JSON.stringify(result, null, 2));
    process.exitCode = { TargetProven: 0, TargetNotProven: 1, ContinuousTargetNotProven: 1, Incomplete: 2 }[result.inFlightEvidence];
  } catch (error) {
    console.log(JSON.stringify({ inFlightEvidence: 'Incomplete', reason: error.message, capacityStatus: 'Capacity-not-verified' }));
    process.exitCode = 2;
  }
}
