import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { verifyFullNetRecoveryEvidence } from '../../eng/deploy/Verify-FullNetRecoveryEvidence.mjs';

const candidate = 'a'.repeat(64);
const time = seconds => new Date(Date.UTC(2026, 10, 11, 0, 0, seconds)).toISOString();
const entry = fileURLToPath(new URL('../../eng/deploy/Verify-FullNetRecoveryEvidence.mjs', import.meta.url));

function fixture(t, databaseProvider = 'PostgreSql') {
  const directory = mkdtempSync(join(tmpdir(), 'fullnet-recovery-evidence-'));
  t.after(() => rmSync(directory, { recursive: true, force: true }));
  const identity = { schemaVersion: 4, drillId: 'isolated-drill', candidateSha256: candidate, databaseProvider };
  const manifest = { ...identity, businessTier: 'core', drillStartedAtUtc: time(0), faultAtUtc: time(60), isolatedAtUtc: time(62),
    lastTrustedCommitAtUtc: time(58), verifiedRecoveryPointAtUtc: time(55), businessRecoveredAtUtc: time(100),
    rpoTargetSeconds: 3, rtoTargetSeconds: 40, receipts: {} };
  const writeManifest = () => writeFileSync(join(directory, 'recovery.json'), JSON.stringify(manifest));
  const write = (check, checkedAtUtc, overrides = {}) => {
    const data = JSON.stringify({ ...identity, check, outcome: 'passed', checkedAtUtc, ...overrides });
    writeFileSync(join(directory, `${check}.json`), data);
    manifest.receipts[check] = createHash('sha256').update(data).digest('hex');
    writeManifest();
  };
  write('database', time(70), { recoveredThroughUtc: time(57) });
  write('files', time(71), { recoveredThroughUtc: time(55) });
  write('keys', time(72));
  write('access', time(80), { revocationsComparedThroughUtc: time(60), unresolvedRevocations: 0 });
  const dispatch = { unresolvedExternalOutcomes: 0, duplicateEffects: 0,
    unresolvedOutbox: 0, unresolvedInbox: 0, activePublisherCount: 1 };
  write('dispatch', time(95), dispatch);
  return { directory, manifest, write, writeManifest, dispatch,
    verify: (expectedProvider = databaseProvider, tier = 'core') => verifyFullNetRecoveryEvidence(directory, candidate, expectedProvider, tier) };
}

test('an external tier binds the targets and requires complete financial reconciliation', t => {
  const f = fixture(t);
  f.manifest.businessTier = 'financial';
  f.writeManifest();
  assert.throws(f.verify, /business tier/);
  const verify = () => f.verify('PostgreSql', 'financial');
  assert.throws(verify, /Financial transaction/);
  const detail = { ...f.dispatch, expectedTransactions: 2, reconciledTransactions: 2, amountMismatches: 0, unmatchedTransactions: 0 };
  for (const wrong of [{ reconciledTransactions: 1 }, { unmatchedTransactions: 1 }, { amountMismatches: 1 },
    { expectedTransactions: 0, reconciledTransactions: 0 }]) {
    f.write('dispatch', time(95), { ...detail, ...wrong });
    assert.throws(verify, /Financial transaction/);
  }
  f.write('dispatch', time(95), detail);
  assert.equal(verify().businessTier, 'financial');
  f.manifest.rtoTargetSeconds = 901;
  f.writeManifest();
  assert.throws(verify, /tier limits/);
});

for (const [tier, rpo, rto] of [['core', 300, 1800], ['ordinary', 1800, 7200], ['rebuildable', 3600, 14400]]) {
  test(tier + ' accepts exact targets and rejects weaker recovery guarantees', t => {
    const f = fixture(t);
    Object.assign(f.manifest, { businessTier: tier, rpoTargetSeconds: rpo, rtoTargetSeconds: rto });
    f.writeManifest();
    assert.equal(f.verify('PostgreSql', tier).rtoMet, true);
    f.manifest.rtoTargetSeconds++;
    f.writeManifest();
    assert.throws(() => f.verify('PostgreSql', tier), /tier limits/);
    if (tier !== 'rebuildable') {
      f.manifest.rtoTargetSeconds = rto;
      f.manifest.rpoTargetSeconds++;
      f.writeManifest();
      assert.throws(() => f.verify('PostgreSql', tier), /tier limits/);
    }
  });
}

for (const wrong of [{ activePublisherCount: 0 }, { activePublisherCount: 2 }, { duplicateEffects: 1 },
  { unresolvedOutbox: 1 }, { unresolvedInbox: 1 }, { duplicateEffects: undefined }]) {
  test('rejects missing or inconsistent dispatch evidence ' + Object.keys(wrong)[0] + '=' + Object.values(wrong)[0], t => {
    const f = fixture(t);
    f.write('dispatch', time(95), { ...f.dispatch, ...wrong });
    assert.throws(f.verify, /unique publisher/);
  });
}

test('joint receipts measure RPO from last commit and RTO from the fault', t => {
  const f = fixture(t);
  assert.deepEqual(f.verify(), { drillId: 'isolated-drill', databaseProvider: 'PostgreSql',
    businessTier: 'core', rpoMs: 3000, rtoMs: 40000, rpoMet: true, rtoMet: true });
});

test('CLI returns measured values with a failure when the frozen target is missed', t => {
  const f = fixture(t, 'Oracle');
  f.manifest.rpoTargetSeconds = 2;
  f.writeManifest();
  const result = spawnSync(process.execPath, [entry, f.directory, candidate, 'Oracle', 'core'], { encoding: 'utf8' });
  assert.equal(result.status, 1, result.stderr);
  assert.deepEqual(JSON.parse(result.stdout), { drillId: 'isolated-drill', databaseProvider: 'Oracle',
    businessTier: 'core', rpoMs: 3000, rtoMs: 40000, rpoMet: false, rtoMet: true });
});

for (const provider of ['SqlServer', 'MySql']) {
  test(`accepts a complete recovery receipt set for ${provider}`, t => {
    const f = fixture(t, provider);
    assert.equal(f.verify().databaseProvider, provider);
  });
}

test('PostgreSQL receipts cannot verify an Oracle recovery of the same release candidate', t => {
  const f = fixture(t);
  assert.throws(() => f.verify('Oracle'), /manifest databaseProvider/);
});

test('requires a supported database provider independently of the receipts', t => {
  const f = fixture(t);
  assert.throws(() => verifyFullNetRecoveryEvidence(f.directory, candidate), /Expected a supported database provider/);
  assert.throws(() => f.verify('Unknown'), /Expected a supported database provider/);
});

test('CLI requires the database provider', t => {
  const f = fixture(t);
  const result = spawnSync(process.execPath, [entry, f.directory, candidate], { encoding: 'utf8' });
  assert.equal(result.status, 1, result.stderr);
  assert.match(result.stderr, /candidate-sha256> <database-provider>/);
});

for (const [name, alter, error] of [
  ['wrong candidate', f => { f.manifest.candidateSha256 = 'b'.repeat(64); f.writeManifest(); }, /manifest identity/],
  ['legacy manifest', f => { f.manifest.schemaVersion = 2; f.writeManifest(); }, /manifest identity/],
  ['manifest without a provider', f => { delete f.manifest.databaseProvider; f.writeManifest(); }, /manifest databaseProvider/],
  ['missing receipt', f => rmSync(join(f.directory, 'files.json')), /files.json must be a regular JSON file/],
  ['altered receipt', f => writeFileSync(join(f.directory, 'keys.json'), '{}'), /keys receipt identity, digest or outcome/],
  ['receipt from another drill with matching digest', f => f.write('keys', time(72), { drillId: 'old-drill' }), /keys receipt identity/],
  ['database receipt from another provider with matching digest', f => f.write('database', time(70),
    { databaseProvider: 'Oracle', recoveredThroughUtc: time(57) }), /database receipt databaseProvider/],
  ['files receipt without a provider', f => f.write('files', time(71),
    { databaseProvider: undefined, recoveredThroughUtc: time(55) }), /files receipt databaseProvider/],
  ['failed dispatch', f => f.write('dispatch', time(95), { outcome: 'failed' }), /dispatch receipt identity, digest or outcome/],
  ['file snapshot too old', f => f.write('files', time(71), { recoveredThroughUtc: time(54) }), /files does not cover the joint recovery point/],
  ['access before isolation', f => f.write('access', time(61)), /access was checked outside the isolated recovery window/],
  ['dispatch before access', f => f.write('dispatch', time(79), f.dispatch), /dispatch must follow access/],
  ['missing revocation reconciliation', f => f.write('access', time(80)), /access.revocationsComparedThroughUtc/],
  ['revocations checked only through the backup', f => f.write('access', time(80), { revocationsComparedThroughUtc: time(55), unresolvedRevocations: 0 }), /revocation evidence must cover the fault/],
  ['unresolved revocation', f => f.write('access', time(80), { revocationsComparedThroughUtc: time(60), unresolvedRevocations: 1 }), /unresolved or unreported revocations/],
  ['unreported external outcomes', f => f.write('dispatch', time(95)), /unresolved or unreported external outcomes/],
  ['unknown external outcome', f => f.write('dispatch', time(95), { unresolvedExternalOutcomes: 1 }), /unresolved or unreported external outcomes/],
  ['nonexistent calendar date', f => { f.manifest.faultAtUtc = '2026-02-30T00:00:00Z'; f.writeManifest(); }, /faultAtUtc is not a valid UTC timestamp/],
]) {
  test(`${name} fails recovery evidence verification`, t => {
    const f = fixture(t);
    alter(f);
    assert.throws(f.verify, error);
  });
}
