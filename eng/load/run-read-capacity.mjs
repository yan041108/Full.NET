import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';
import { collectReadInFlight, prometheusQueryEndpoint, readScope, readScopeConfig } from './read-in-flight.mjs';
import { checkReadSpans, readMinimumContinuousTargetMs, readSpanRecords } from './read-span-in-flight.mjs';

function steadyDurationMs(steady) {
  const match = /^([1-9]\d*)(s|m|h)$/.exec(steady);
  const millis = match && Number(match[1]) * { s: 1_000, m: 60_000, h: 3_600_000 }[match[2]];
  if (!Number.isSafeInteger(millis)) throw new Error('Invalid steady duration in the load profile.');
  return millis;
}

export function assessGenerator(summary, execution, spec, profile) {
  const failed = (result, reason) => ({ result, reason });
  if (execution.exitCode === 99) return failed('LoadBudgetFailed', 'k6 threshold or scheduler budget failed.');
  if (execution.exitCode !== 0 || summary?.scenario !== 'read-heavy' ||
      summary.profile !== spec.profile || summary.provider !== spec.provider || summary.model !== spec.model ||
      summary.targetInFlight !== profile.targetInFlight || summary.generatorPlan?.requireTarget !== true ||
      summary.generatorPlan.calibrationSeconds !== undefined ||
      summary.generatorPlan.duration !== profile.phases.steady) {
    return failed('Incomplete', 'Missing or mismatched summary for this k6 target run.');
  }

  const count = summary.metrics?.http_reqs?.values?.count;
  const thresholds = spec.model === 'open_loop'
    ? { ...profile.thresholds, dropped_iterations: ['count==0'] }
    : profile.thresholds;
  if (!Number.isSafeInteger(count) || count <= 0 || Object.entries(thresholds).some(([metric, rules]) =>
    rules.some(rule => summary.metrics?.[metric]?.thresholds?.[rule]?.ok !== true))) {
    return failed('Incomplete', 'Request count or passing k6 threshold results are missing.');
  }
  if (spec.model === 'open_loop' && summary.droppedIterations !== 0) {
    return failed('Incomplete', 'The open-loop zero-drop result is missing or inconsistent.');
  }

  const start = summary.scenarioStartedAtMs;
  const end = start + steadyDurationMs(profile.phases.steady);
  if (![start, end, execution.launchedAtMs, execution.finishedAtMs].every(Number.isSafeInteger) ||
      start < execution.launchedAtMs || end > execution.finishedAtMs) {
    return failed('Incomplete', 'The k6 scenario clock does not establish the full steady window.');
  }
  return { result: 'LoadBudgetsMet', startUtc: new Date(start).toISOString(), endUtc: new Date(end).toISOString() };
}

async function runK6(spec, profile, baseUrl) {
  const accountsFile = process.env.FULLNET_READ_ACCOUNTS_FILE;
  if (!process.env.FULLNET_READ_BEARER_TOKEN && process.env.FULLNET_READ_ACCOUNTS_JSON === undefined && accountsFile === undefined) {
    throw new Error('FULLNET_READ_BEARER_TOKEN, FULLNET_READ_ACCOUNTS_JSON or FULLNET_READ_ACCOUNTS_FILE is required.');
  }
  if (accountsFile !== undefined && !accountsFile.trim()) {
    throw new Error('FULLNET_READ_ACCOUNTS_FILE must name a file.');
  }
  const scratch = await mkdtemp(path.join(tmpdir(), 'fullnet-read-capacity-'));
  try {
    const config = path.join(scratch, 'k6-config.json');
    const summaryFile = path.join(scratch, 'k6-summary.json');
    await writeFile(config, '{}');

    // 单发生器使用此轮的 profile。避免用户级 k6 配置写出云端结果或替换执行场景。
    const hostEnv = Object.fromEntries(Object.entries(process.env).filter(([key]) => !/^(K6_|FULLNET_READ_CALIBRATION_SECONDS$)/i.test(key)));
    const script = fileURLToPath(new URL('k6/scenarios/read-heavy.js', import.meta.url));
    const launchedAtMs = Date.now();
    const child = spawn(process.env.FULLNET_K6_EXE || 'k6',
      ['run', '--quiet', '--no-color', '--config', config, '--summary-trend-stats', 'avg,p(50),p(95),p(99)', script],
      {
        windowsHide: true,
        stdio: ['ignore', 'ignore', 'inherit'],
        env: {
          ...hostEnv,
          ...(accountsFile === undefined ? {} : { FULLNET_READ_ACCOUNTS_FILE: path.resolve(accountsFile) }),
          FULLNET_BASE_URL: baseUrl,
          FULLNET_LOAD_PROFILE: spec.profile,
          FULLNET_DB_PROVIDER: spec.provider,
          FULLNET_LOAD_MODEL: spec.model,
          FULLNET_READ_REQUIRE_TARGET: '1',
          FULLNET_READ_SUMMARY_FILE: summaryFile,
        },
      });
    const timeout = setTimeout(() => child.kill(), steadyDurationMs(profile.phases.steady) + 120_000);
    const [exitCode] = await once(child, 'close').finally(() => clearTimeout(timeout));
    const finishedAtMs = Date.now();
    const summary = await readFile(summaryFile, 'utf8')
      .then(JSON.parse, error => error.code === 'ENOENT' ? null : Promise.reject(error));
    return { exitCode, launchedAtMs, finishedAtMs, summary };
  } finally {
    await rm(scratch, { recursive: true, force: true });
  }
}

if (import.meta.main) {
  const report = { scenario: 'read-heavy', result: 'Incomplete', capacityStatus: 'Capacity-not-verified' };
  try {
    const [manifestPath, mode, ...inputs] = process.argv.slice(2);
    const replay = mode === '--replay-spans';
    const generatorOnly = mode === '--k6-only';
    if (!manifestPath || !mode || inputs.length !== (replay ? 2 : 0) ||
        (mode.startsWith('--') && !replay && !generatorOnly)) {
      throw new Error('Usage: node eng/load/run-read-capacity.mjs MANIFEST {PROMETHEUS_BASE_URL | --k6-only | --replay-spans K6_REPORT OTLP_NDJSON}');
    }
    const manifest = JSON.parse(await readFile(manifestPath, 'utf8'));
    const spec = readScopeConfig(manifest);
    const endpoint = replay || generatorOnly ? null : prometheusQueryEndpoint(mode);
    const apiUrl = new URL(manifest.baseUrl);
    if (!['http:', 'https:'].includes(apiUrl.protocol) || apiUrl.username || apiUrl.password || apiUrl.search || apiUrl.hash) {
      throw new Error('Use an HTTP(S) API base URL without credentials, query parameters or fragments.');
    }
    const profile = JSON.parse(await readFile(new URL(`profiles/${spec.profile}.json`, import.meta.url), 'utf8'));
    const minimumContinuousTargetMs = readMinimumContinuousTargetMs(manifest, steadyDurationMs(profile.phases.steady));
    if (minimumContinuousTargetMs !== undefined) {
      if (endpoint) throw new Error('Use --replay-spans to check minimumContinuousTargetMs.');
      report.minimumContinuousTargetMs = minimumContinuousTargetMs;
    }
    report.baseUrl = apiUrl.href.replace(/\/$/, '');
    report.scope = spec;
    if (replay) {
      const saved = JSON.parse(await readFile(inputs[0], 'utf8'));
      // 复算绑定原始发生器的入口、副本和遥测归属，避免给报告更换被测范围。
      if (saved?.scenario !== report.scenario || saved.baseUrl !== report.baseUrl ||
          !isDeepStrictEqual(saved.scope, spec) || !saved.k6) {
        throw new Error('The saved k6 report does not match the API base URL and telemetry scope.');
      }
      report.k6 = saved.k6;
    } else {
      report.k6 = await runK6(spec, profile, report.baseUrl);
    }
    const generator = assessGenerator(report.k6.summary, report.k6, spec, profile);
    if (generator.result !== 'LoadBudgetsMet' || generatorOnly) {
      Object.assign(report, generator);
    } else if (replay) {
      const application = await checkReadSpans({ ...manifest, startUtc: generator.startUtc, endUtc: generator.endUtc },
        profile.targetInFlight, readSpanRecords(inputs[1]));
      const spanCount = Object.values(application.successfulSpansByInstance).reduce((sum, count) => sum + count, 0);
      // 每个 k6 请求至多对应一条匹配的服务端 span。超额说明采集范围无法归属于本轮。
      if (spanCount > report.k6.summary.metrics.http_reqs.values.count) {
        throw new Error('The span count exceeds the requests in the saved k6 run.');
      }
      report.application = application;
      report.result = {
        TargetProven: 'SpanTargetAndLoadBudgetsMet',
        TargetNotProven: 'TargetNotProven',
        ContinuousTargetNotProven: 'ContinuousTargetNotProven',
        Incomplete: 'Incomplete',
      }[application.inFlightEvidence];
    } else {
      const scope = readScope({ ...manifest, startUtc: generator.startUtc, endUtc: generator.endUtc });
      report.application = await collectReadInFlight(scope, profile.targetInFlight, endpoint);
      report.result = {
        TargetObserved: 'SampledTargetAndLoadBudgetsMet',
        TargetNotObserved: 'TargetNotObserved',
        Incomplete: 'Incomplete',
      }[report.application.inFlightEvidence];
    }
  } catch (error) {
    report.reason = error.message;
  }
  console.log(JSON.stringify(report, null, 2));
  process.exitCode = {
    LoadBudgetsMet: 0, SampledTargetAndLoadBudgetsMet: 0, SpanTargetAndLoadBudgetsMet: 0,
    LoadBudgetFailed: 1, TargetNotObserved: 1, TargetNotProven: 1, ContinuousTargetNotProven: 1, Incomplete: 2,
  }[report.result];
}
