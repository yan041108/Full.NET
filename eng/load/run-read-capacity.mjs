import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';
import { collectReadInFlight, prometheusQueryEndpoint, readScope, readScopeConfig } from './read-in-flight.mjs';
import { checkReadSpans, readMinimumContinuousTargetMs, readSpanRecords } from './read-span-in-flight.mjs';
import { isValidOpenRamp, readDurationMs, readMetric, readOpenRampSeconds, readThresholds } from './k6/lib/read-plan.mjs';
import { startReadSoakCredentials } from './read-soak-credentials.mjs';

function steadyDurationMs(steady) {
  const millis = readDurationMs(steady);
  if (!Number.isFinite(millis)) throw new Error('Invalid steady duration in the load profile.');
  return millis;
}

export function assessGenerator(summary, execution, spec, profile) {
  const failed = (result, reason) => ({ result, reason });
  if (execution.exitCode === 99) return failed('LoadBudgetFailed', 'k6 threshold or scheduler budget failed.');
  const requestedRamp = summary?.generatorPlan?.rampSeconds;
  const rampSeconds = requestedRamp === undefined ? 0 : requestedRamp;
  const managedCredentials = execution.credentialIssuances !== undefined;
  if (execution.exitCode !== 0 || summary?.scenario !== 'read-heavy' ||
      summary.profile !== spec.profile || summary.provider !== spec.provider || summary.model !== spec.model ||
      summary.targetInFlight !== profile.targetInFlight || summary.generatorPlan?.requireTarget !== true ||
      summary.generatorPlan.calibrationSeconds !== undefined ||
      (summary.generatorPlan?.managedCredentials === true) !== managedCredentials ||
      summary.generatorPlan.duration !== profile.phases.steady || !isValidOpenRamp(rampSeconds, spec.model)) {
    return failed('Incomplete', 'Missing or mismatched summary for this k6 target run.');
  }
  if (managedCredentials && (spec.profile !== 'soak' || !Number.isSafeInteger(execution.credentialIssuances) ||
      execution.credentialIssuances < 2 || summary.accountCount !== 2)) {
    return failed('Incomplete', 'Evidence of managed soak credential rotation is missing.');
  }

  const requestMetric = readMetric('http_reqs', rampSeconds > 0, managedCredentials);
  const totalCount = summary.metrics?.http_reqs?.values?.count;
  const count = summary.metrics?.[requestMetric]?.values?.count;
  const thresholds = readThresholds(profile, spec.model, rampSeconds, managedCredentials);
  if (!Number.isSafeInteger(totalCount) || !Number.isSafeInteger(count) || count <= 0 || count > totalCount ||
      Object.entries(thresholds).some(([metric, rules]) =>
    rules.some(rule => summary.metrics?.[metric]?.thresholds?.[rule]?.ok !== true))) {
    return failed('Incomplete', 'Request count or passing k6 threshold results are missing.');
  }
  if (spec.model === 'open_loop' && summary.droppedIterations !== 0) {
    return failed('Incomplete', 'The open-loop zero-drop result is missing or inconsistent.');
  }

  const scenarioStart = summary.scenarioStartedAtMs;
  const start = scenarioStart + rampSeconds * 1_000;
  const end = start + steadyDurationMs(profile.phases.steady);
  if (![scenarioStart, start, end, execution.launchedAtMs, execution.finishedAtMs].every(Number.isSafeInteger) ||
      scenarioStart < execution.launchedAtMs || end > execution.finishedAtMs) {
    return failed('Incomplete', 'The k6 scenario clock does not establish the full steady window.');
  }
  return { result: 'LoadBudgetsMet', startUtc: new Date(start).toISOString(), endUtc: new Date(end).toISOString() };
}

async function runK6(spec, profile, baseUrl) {
  const rampSeconds = readOpenRampSeconds(process.env.FULLNET_READ_OPEN_RAMP_SECONDS, spec.model);
  const accountsFile = process.env.FULLNET_READ_ACCOUNTS_FILE;
  const accountsJson = process.env.FULLNET_READ_ACCOUNTS_JSON;
  const soakAccounts = process.env.FULLNET_READ_SOAK_ACCOUNTS_JSON;
  const staticCredentials = Boolean(process.env.FULLNET_READ_BEARER_TOKEN) || accountsJson !== undefined || accountsFile !== undefined;
  if (!staticCredentials && soakAccounts === undefined) {
    throw new Error('FULLNET_READ_BEARER_TOKEN, FULLNET_READ_ACCOUNTS_JSON, FULLNET_READ_ACCOUNTS_FILE or FULLNET_READ_SOAK_ACCOUNTS_JSON is required.');
  }
  if (soakAccounts !== undefined && (staticCredentials || spec.profile !== 'soak')) {
    throw new Error('Managed soak credentials are exclusive to the soak profile and cannot be combined with static credentials.');
  }
  if (accountsFile !== undefined && !accountsFile.trim()) {
    throw new Error('FULLNET_READ_ACCOUNTS_FILE must name a file.');
  }
  const scratch = await mkdtemp(path.join(tmpdir(), 'fullnet-read-capacity-'));
  let credentials;
  try {
    const config = path.join(scratch, 'k6-config.json');
    const summaryFile = path.join(scratch, 'k6-summary.json');
    await writeFile(config, '{}');

    // 单发生器使用此轮的 profile。避免用户级 k6 配置写出云端结果或替换执行场景。
    // 账号密码只由本地签发进程读取；k6 只接收短期令牌入口与本轮的访问凭据。
    const hostEnv = Object.fromEntries(Object.entries(process.env).filter(([key]) =>
      !/^(K6_|FULLNET_READ_SOAK_|FULLNET_READ_CALIBRATION_SECONDS$)/i.test(key)));
    if (soakAccounts !== undefined) credentials = await startReadSoakCredentials(baseUrl, soakAccounts);
    const script = fileURLToPath(new URL('k6/scenarios/read-heavy.js', import.meta.url));
    const launchedAtMs = Date.now();
    const child = spawn(process.env.FULLNET_K6_EXE || 'k6',
      ['run', '--quiet', '--no-color', '--config', config, '--summary-trend-stats', 'avg,p(50),p(95),p(99)',
        // 受管令牌通过 setup 交给虚拟用户，关闭 REST API，避免额外的访问入口。
        ...(credentials ? ['--address='] : []), script],
      {
        windowsHide: true,
        stdio: ['ignore', 'ignore', 'inherit'],
        env: {
          ...hostEnv,
          ...(accountsFile === undefined ? {} : { FULLNET_READ_ACCOUNTS_FILE: path.resolve(accountsFile) }),
          ...(credentials ? { FULLNET_READ_SOAK_CREDENTIAL_URL: credentials.url, FULLNET_READ_SOAK_CREDENTIAL_KEY: credentials.key } : {}),
          FULLNET_BASE_URL: baseUrl,
          FULLNET_LOAD_PROFILE: spec.profile,
          FULLNET_DB_PROVIDER: spec.provider,
          FULLNET_LOAD_MODEL: spec.model,
          FULLNET_READ_REQUIRE_TARGET: '1',
          FULLNET_READ_SUMMARY_FILE: summaryFile,
        },
      });
    const timeout = setTimeout(() => child.kill(), steadyDurationMs(profile.phases.steady) + rampSeconds * 1_000 + 120_000);
    const [exitCode] = await once(child, 'close').finally(() => clearTimeout(timeout));
    const finishedAtMs = Date.now();
    const summary = await readFile(summaryFile, 'utf8')
      .then(JSON.parse, error => error.code === 'ENOENT' ? null : Promise.reject(error));
    return { exitCode, launchedAtMs, finishedAtMs, summary,
      ...(credentials ? { credentialIssuances: credentials.issuances } : {}) };
  } finally {
    try {
      await credentials?.close();
    } finally {
      await rm(scratch, { recursive: true, force: true });
    }
  }
}

// 单场景入口只描述已证明的范围。稳态、恢复与端到端容量需独立的业务和故障证据。
export function readEvidenceLevel(report) {
  if (report.result === 'LoadBudgetsMet') return 'GeneratorOnly';
  if (report.result === 'SampledTargetAndLoadBudgetsMet' &&
      report.application?.inFlightEvidence === 'TargetObserved') return 'SampledPeak';
  if (report.result !== 'SpanTargetAndLoadBudgetsMet' ||
      report.application?.inFlightEvidence !== 'TargetProven') return 'Unverified';
  const required = report.minimumContinuousTargetMs;
  if (required === undefined) return 'SpanPeak';
  if (!Number.isSafeInteger(required) || required < 1 || required !== report.application.minimumContinuousTargetMs ||
      !/^\d+$/u.test(report.application.longestAtTargetNs) ||
      BigInt(report.application.longestAtTargetNs) < BigInt(required) * 1_000_000n) return 'Unverified';
  return 'ContinuousWindow';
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
      // 允许对历史无门槛记录追加诊断。已有采集目标不可在复算时删减。
      if (saved.minimumContinuousTargetMs !== undefined &&
          (!Number.isSafeInteger(saved.minimumContinuousTargetMs) || saved.minimumContinuousTargetMs < 1 ||
           minimumContinuousTargetMs === undefined || minimumContinuousTargetMs < saved.minimumContinuousTargetMs)) {
        throw new Error('Replay cannot relax the captured minimumContinuousTargetMs.');
      }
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
      // 升压末尾的请求可能跨入稳态。使用全程请求数校验 span 上界，具体区间仍由复算工具裁剪。
      const countMetric = readMetric('http_reqs', false, report.k6.credentialIssuances !== undefined);
      if (spanCount > report.k6.summary.metrics[countMetric].values.count) {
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
  report.evidenceLevel = readEvidenceLevel(report);
  console.log(JSON.stringify(report, null, 2));
  process.exitCode = {
    LoadBudgetsMet: 0, SampledTargetAndLoadBudgetsMet: 0, SpanTargetAndLoadBudgetsMet: 0,
    LoadBudgetFailed: 1, TargetNotObserved: 1, TargetNotProven: 1, ContinuousTargetNotProven: 1, Incomplete: 2,
  }[report.result];
}
