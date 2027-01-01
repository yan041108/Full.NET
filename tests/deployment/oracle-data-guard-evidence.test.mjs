import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { verifyOracleRoleTransition } from '../../eng/deploy/oracle-data-guard/Verify-RoleTransition.mjs';

const pdb = 'FULLNET';
const guid = '8fa0112233445566778899aabbccddee';
const entry = fileURLToPath(new URL('../../eng/deploy/oracle-data-guard/Verify-RoleTransition.mjs', import.meta.url));

function snapshot(databaseUniqueName, peer, primary = false, clock = '01:00:00') {
  return {
    schemaVersion: 2,
    container: 'CDB$ROOT',
    databaseId: '3120213841',
    databaseUniqueName,
    capturedAtUtc: `2026-12-30T${clock}.000Z`,
    role: primary ? 'PRIMARY' : 'PHYSICAL STANDBY',
    openMode: primary ? 'READ WRITE' : 'MOUNTED',
    pdbs: [{ name: pdb, guid, openMode: primary ? 'READ WRITE' : 'MOUNTED', restricted: primary ? 'NO' : null }],
    physicalDestinations: primary ? [{
      databaseUniqueName: peer, status: 'VALID', gapStatus: 'NO GAP', recoveryMode: 'MANAGED REAL TIME APPLY'
    }] : [],
    redoLag: primary ? [] : ['transport lag', 'apply lag'].map(name => ({
      name, sourceDatabaseUniqueName: peer, value: '+00 00:00:00',
      datumTime: `12/30/2026 ${clock}`, timeComputed: `12/30/2026 ${clock}`
    })),
    redoApply: primary ? { recoveryStartedAt: null, lastAppliedRedoAt: null } : {
      recoveryStartedAt: clock.startsWith('01:01:') ? '2026-12-30T01:00:45' : '2026-12-30T00:59:00',
      lastAppliedRedoAt: `2026-12-30T${clock}`
    }
  };
}

function exchanged() {
  return [
    snapshot('east', 'west', true),
    snapshot('west', 'east'),
    snapshot('west', 'east', false, '01:00:10'),
    snapshot('west', 'east', true, '01:01:00'),
    snapshot('east', 'west', false, '01:01:00'),
    snapshot('east', 'west', false, '01:01:10')
  ];
}

test('verifies the role exchange for the same database and PDB', () => {
  assert.deepEqual(verifyOracleRoleTransition('fullnet', ...exchanged()), {
    databaseId: '3120213841', pdb, formerPrimary: 'east', currentPrimary: 'west', roleTransitionVerified: true,
    redoProgress: {
      before: { source: 'east', standby: 'west', transportLag: '+00 00:00:00', applyLag: '+00 00:00:00',
        lastAppliedRedoAt: '2026-12-30T01:00:10' },
      after: { source: 'west', standby: 'east', transportLag: '+00 00:00:00', applyLag: '+00 00:00:00',
        lastAppliedRedoAt: '2026-12-30T01:01:10' }
    }
  });
});

test('rejects a second writable primary and a copied before snapshot', () => {
  const copies = exchanged();
  copies[5] = copies[0];
  assert.throws(() => verifyOracleRoleTransition(pdb, ...copies), /not a physical standby/);
  assert.throws(() => verifyOracleRoleTransition(pdb, ...copies.slice(0, 3), ...copies.slice(0, 3)), /did not exchange roles/);
});

test('rejects another database, another PDB, and PDB-level captures', () => {
  for (const [modify, error] of [
    [e => { e[1].databaseId = '3120213842'; }, /one database/],
    [e => { e[3].pdbs[0].guid = 'af00112233445566778899aabbccddee'; }, /same read-only or mounted PDB/],
    [e => { e[0].container = pdb; }, /CDB root/]
  ]) {
    const evidence = exchanged();
    modify(evidence);
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), error);
  }
});

test('rejects a read-only or restricted PDB on the new primary', () => {
  for (const [openMode, restricted] of [['READ ONLY', 'NO'], ['READ WRITE', 'YES']]) {
    const evidence = exchanged();
    Object.assign(evidence[3].pdbs[0], { openMode, restricted });
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /does not accept normal writes/);
  }
});

test('rejects reversed or reused role observations on either member', () => {
  for (const index of [3, 4]) {
    const evidence = exchanged();
    evidence[index].capturedAtUtc = '2026-12-30T00:59:00.000Z';
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /must follow/);
  }
});

test('rejects a nonexistent date in database snapshot metadata', () => {
  const evidence = exchanged();
  evidence[0].capturedAtUtc = '2026-02-30T01:00:00.000Z';
  assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /CDB root snapshots/);
});

test('rejects an idle, disconnected, or unrelated redo destination', () => {
  for (const changed of [
    { recoveryMode: 'IDLE' },
    { gapStatus: 'RESOLVABLE GAP' },
    { status: 'ERROR' },
    { databaseUniqueName: 'other' }
  ]) {
    const evidence = exchanged();
    Object.assign(evidence[3].physicalDestinations[0], changed);
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /no valid no-gap managed redo destination/);
  }
});

test('rejects stale lag data even when Oracle recalculates the metric', () => {
  for (const index of [0, 1]) {
    const evidence = exchanged();
    evidence[5].redoLag[index].datumTime = evidence[4].redoLag[index].datumTime;
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /After transition standby .* datum did not advance/);
  }
});

test('rejects invalid or ambiguous lag observations from the expected source', () => {
  for (const [modify, error] of [
    [rows => { rows[0].sourceDatabaseUniqueName = 'other'; }, /one transport lag sample from east/],
    [rows => { rows.push({ ...rows[1] }); }, /one apply lag sample from east/],
    [rows => { rows[0].value = 'UNKNOWN'; }, /invalid transport lag sample/],
    [rows => { rows[0].datumTime = '02/30/2026 01:00:00'; }, /invalid transport lag sample/],
    [rows => { rows[1].timeComputed = '12/30/2026 00:01:00'; }, /invalid apply lag sample/]
  ]) {
    const evidence = exchanged();
    modify(evidence[2].redoLag);
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), error);
  }
});

test('requires the same media recovery operation and forward apply progress before and after transition', () => {
  for (const [index, changes, error] of [
    [2, { lastAppliedRedoAt: '2026-12-30T01:00:00' }, /Before transition standby last applied redo did not advance/],
    [5, { lastAppliedRedoAt: null }, /After transition standby last applied redo did not advance/],
    [5, { recoveryStartedAt: '2026-12-30T01:01:01' }, /After transition standby must have the same media recovery start/]
  ]) {
    const evidence = exchanged();
    Object.assign(evidence[index].redoApply, changes);
    assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), error);
  }
});

test('rejects reused standby observations and a before sample taken after promotion', () => {
  const evidence = exchanged();
  evidence[2].capturedAtUtc = evidence[1].capturedAtUtc;
  assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /strictly chronological/);
  evidence[2].capturedAtUtc = evidence[3].capturedAtUtc;
  assert.throws(() => verifyOracleRoleTransition(pdb, ...evidence), /must follow/);
});

test('CLI accepts UTF-8 snapshots and emits a nonzero status for incomplete evidence', t => {
  const root = mkdtempSync(join(tmpdir(), 'oracle-data-guard-evidence-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const files = exchanged().map((evidence, index) => {
    const file = join(root, `snapshot-${index}.json`);
    writeFileSync(file, '\uFEFF' + JSON.stringify(evidence));
    return file;
  });
  const verified = spawnSync(process.execPath, [entry, pdb, ...files], { encoding: 'utf8' });
  assert.equal(verified.status, 0, verified.stderr);
  assert.equal(JSON.parse(verified.stdout).roleTransitionVerified, true);
  const incomplete = spawnSync(process.execPath, [entry, pdb, ...files.slice(0, 4)], { encoding: 'utf8' });
  assert.equal(incomplete.status, 2);
  assert.equal(incomplete.stdout, '');
  writeFileSync(files[5], '');
  const failed = spawnSync(process.execPath, [entry, pdb, ...files], { encoding: 'utf8' });
  assert.equal(failed.status, 1);
  assert.equal(failed.stdout, '');
  assert.match(failed.stderr, /Could not read one of the six/);
});
