import { createHash } from 'node:crypto';
import { lstatSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const sha256 = /^[a-f0-9]{64}$/u;
const utc = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{3})?Z$/u;
const recoverySchemaVersion = 4;
// 业务等级由演练前冻结的部署输入指定。资金场景的 RPO 还须核对每笔结果。
const limits = new Map([
  ['financial', { rto: 900 }],
  ['core', { rpo: 300, rto: 1800 }],
  ['ordinary', { rpo: 1800, rto: 7200 }],
  ['rebuildable', { rto: 14400 }],
]);
const databaseProviders = new Set(['SqlServer', 'MySql', 'PostgreSql', 'Oracle']);
const checks = ['database', 'files', 'keys', 'access', 'dispatch'];

function requireCondition(condition, message) {
  if (!condition) throw new Error(message);
}

function readReceipt(directory, name) {
  const path = join(directory, name);
  const info = lstatSync(path, { throwIfNoEntry: false });
  requireCondition(info?.isFile() && info.size <= 64 * 1024, `${name} must be a regular JSON file of at most 64 KiB`);
  const bytes = readFileSync(path);
  let data;
  try { data = JSON.parse(bytes.toString('utf8')); }
  catch { throw new Error(`${name} contains invalid JSON`); }
  requireCondition(data !== null && typeof data === 'object' && !Array.isArray(data), `${name} must contain a JSON object`);
  return { data, digest: createHash('sha256').update(bytes).digest('hex') };
}

function time(value, field) {
  requireCondition(typeof value === 'string' && utc.test(value), `${field} must be a UTC timestamp`);
  const instant = Date.parse(value);
  const canonical = value.includes('.') ? value : value.replace('Z', '.000Z');
  requireCondition(Number.isFinite(instant) && new Date(instant).toISOString() === canonical, `${field} is not a valid UTC timestamp`);
  return instant;
}

function target(value, field) {
  requireCondition(Number.isSafeInteger(value) && value >= 0 && Number.isSafeInteger(value * 1000), `${field} must be non-negative integer seconds`);
  return value * 1000;
}

/**
 * 复核指定数据库提供程序的联合演练回执并计算时间指标。运行验证由各回执签发步骤完成。
 * @param {string} directory 脱敏回执目录。
 * @param {string} expectedCandidateSha256 已冻结发布候选的摘要。
 * @param {string} expectedDatabaseProvider 已冻结部署配置的数据库提供程序。
 * @param {string} expectedTier 演练前选定的业务等级，混合业务使用最高等级。
 */
export function verifyFullNetRecoveryEvidence(directory, expectedCandidateSha256, expectedDatabaseProvider, expectedTier) {
  requireCondition(typeof expectedCandidateSha256 === 'string' && sha256.test(expectedCandidateSha256), 'Expected a trusted candidate SHA-256');
  requireCondition(databaseProviders.has(expectedDatabaseProvider), 'Expected a supported database provider');
  const { data: manifest } = readReceipt(directory, 'recovery.json');
  requireCondition(manifest.schemaVersion === recoverySchemaVersion && manifest.candidateSha256 === expectedCandidateSha256
    && typeof manifest.drillId === 'string' && /^[a-z0-9][a-z0-9-]{0,63}$/u.test(manifest.drillId), 'Invalid recovery manifest identity');
  // 同一发布产物可以部署到不同数据库，候选摘要无法区分演练使用的提供程序。
  requireCondition(manifest.databaseProvider === expectedDatabaseProvider, 'Recovery manifest databaseProvider does not match the expected provider');
  const started = time(manifest.drillStartedAtUtc, 'drillStartedAtUtc');
  const fault = time(manifest.faultAtUtc, 'faultAtUtc');
  const isolated = time(manifest.isolatedAtUtc, 'isolatedAtUtc');
  const restored = time(manifest.businessRecoveredAtUtc, 'businessRecoveredAtUtc');
  const lastCommit = time(manifest.lastTrustedCommitAtUtc, 'lastTrustedCommitAtUtc');
  const recoveryPoint = time(manifest.verifiedRecoveryPointAtUtc, 'verifiedRecoveryPointAtUtc');
  requireCondition(started <= fault && started <= isolated && fault <= restored && isolated <= restored
    && recoveryPoint <= lastCommit && lastCommit <= fault, 'Recovery timeline is out of order');
  const rpoTarget = target(manifest.rpoTargetSeconds, 'rpoTargetSeconds');
  const rtoTarget = target(manifest.rtoTargetSeconds, 'rtoTargetSeconds');
  const limit = limits.get(expectedTier);
  requireCondition(limit && manifest.businessTier === expectedTier, 'Missing or mismatched recovery business tier');
  requireCondition(manifest.rtoTargetSeconds <= limit.rto &&
    (limit.rpo === undefined || manifest.rpoTargetSeconds <= limit.rpo), 'Recovery targets exceed tier limits');

  // 固定文件名和摘要阻止将其他演练的单项成功回执拼接进来。
  const checked = new Map();
  for (const check of checks) {
    const { data, digest } = readReceipt(directory, `${check}.json`);
    requireCondition(manifest.receipts?.[check] === digest && data.schemaVersion === recoverySchemaVersion && data.check === check
      && data.drillId === manifest.drillId && data.candidateSha256 === expectedCandidateSha256 && data.outcome === 'passed',
    `${check} receipt identity, digest or outcome is invalid`);
    requireCondition(data.databaseProvider === expectedDatabaseProvider, `${check} receipt databaseProvider does not match the expected provider`);
    const checkedAt = time(data.checkedAtUtc, `${check}.checkedAtUtc`);
    requireCondition(checkedAt >= Math.max(fault, isolated) && checkedAt <= restored, `${check} was checked outside the isolated recovery window`);
    if (check === 'database' || check === 'files') {
      const recoveredThrough = time(data.recoveredThroughUtc, `${check}.recoveredThroughUtc`);
      requireCondition(recoveryPoint <= recoveredThrough && recoveredThrough <= fault, `${check} does not cover the joint recovery point`);
    }
    if (check === 'access') {
      const comparedThrough = time(data.revocationsComparedThroughUtc, 'access.revocationsComparedThroughUtc');
      requireCondition(comparedThrough >= fault && comparedThrough <= checkedAt, 'Access revocation evidence must cover the fault and precede its check');
      requireCondition(data.unresolvedRevocations === 0, 'Access has unresolved or unreported revocations');
    }
    if (check === 'dispatch') {
      requireCondition(data.unresolvedExternalOutcomes === 0, 'Dispatch has unresolved or unreported external outcomes');
      requireCondition(data.duplicateEffects === 0 && data.unresolvedOutbox === 0 && data.unresolvedInbox === 0
        && data.activePublisherCount === 1, 'Dispatch requires a unique publisher, no duplicate effects and reconciled Outbox/Inbox');
      if (expectedTier === 'financial') {
        requireCondition(Number.isSafeInteger(data.expectedTransactions) && data.expectedTransactions > 0
          && data.expectedTransactions === data.reconciledTransactions && data.amountMismatches === 0
          && data.unmatchedTransactions === 0, 'Financial transaction reconciliation is incomplete');
      }
    }
    checked.set(check, checkedAt);
  }
  requireCondition(checked.get('access') >= Math.max(checked.get('database'), checked.get('files'), checked.get('keys'))
    && checked.get('dispatch') >= checked.get('access'), 'Access must follow data and key checks, and dispatch must follow access');

  const rpoMs = lastCommit - recoveryPoint;
  const rtoMs = restored - fault;
  return { drillId: manifest.drillId, databaseProvider: expectedDatabaseProvider, businessTier: expectedTier,
    rpoMs, rtoMs, rpoMet: rpoMs <= rpoTarget, rtoMet: rtoMs <= rtoTarget };
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  try {
    requireCondition(process.argv.length === 6, 'Usage: node Verify-FullNetRecoveryEvidence.mjs <evidence-directory> <candidate-sha256> <database-provider> <business-tier>');
    const result = verifyFullNetRecoveryEvidence(...process.argv.slice(2));
    console.log(JSON.stringify(result));
    if (!result.rpoMet || !result.rtoMet) process.exitCode = 1;
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
