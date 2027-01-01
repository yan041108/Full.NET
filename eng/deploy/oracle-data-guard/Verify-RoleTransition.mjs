import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

const readOnlyModes = new Set(['MOUNTED', 'READ ONLY', 'READ ONLY WITH APPLY']);
const managedModes = new Set([
  'MANAGED', 'MANAGED REAL TIME APPLY', 'MANAGED WITH QUERY', 'MANAGED REAL TIME APPLY WITH QUERY'
]);
const identifier = /^[a-z0-9_$#]{1,128}$/i;
const utcTimestamp = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$/;
const applyTimestamp = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}$/;
const lagTimestamp = /^(\d{2})\/(\d{2})\/(\d{4}) (\d{2}:\d{2}:\d{2})$/;
const lagInterval = /^\+\d{1,9} (?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d(?:\.\d{1,9})?$/;
const equalName = (left, right) => typeof left === 'string' && typeof right === 'string'
  && left.toUpperCase() === right.toUpperCase();

function requireCondition(condition, message) {
  if (!condition) throw new Error(message);
}

function isSnapshotTime(value) {
  if (typeof value !== 'string' || !utcTimestamp.test(value)) return false;
  const date = new Date(value);
  return Number.isFinite(date.getTime()) && date.toISOString() === value;
}

function localTimeOrder(value) {
  if (typeof value !== 'string' || !applyTimestamp.test(value)) return Number.NaN;
  // 使用 UTC 日历检查日期有效性和排序，不转换或比较不同数据库时钟。
  const sortable = `${value}.000Z`;
  return isSnapshotTime(sortable) ? Date.parse(sortable) : Number.NaN;
}

function lagTimeOrder(value) {
  if (typeof value !== 'string') return Number.NaN;
  const parts = lagTimestamp.exec(value);
  if (!parts) return Number.NaN;
  const [, month, day, year, clock] = parts;
  return localTimeOrder(`${year}-${month}-${day}T${clock}`);
}

function findPdb(snapshot, name, label) {
  const matches = snapshot.pdbs.filter(pdb => equalName(pdb?.name, name));
  requireCondition(matches.length === 1, `${label} must contain exactly one matching PDB`);
  const [pdb] = matches;
  requireCondition(/^[a-f0-9]{32}$/i.test(pdb.guid), `${label} has an invalid PDB GUID`);
  return pdb;
}

function verifyPair(primary, standby, pdbName, phase) {
  for (const snapshot of [primary, standby]) {
    requireCondition(snapshot?.schemaVersion === 2 && snapshot.container === 'CDB$ROOT'
      && typeof snapshot.databaseId === 'string' && /^[1-9]\d*$/.test(snapshot.databaseId)
      && typeof snapshot.databaseUniqueName === 'string' && identifier.test(snapshot.databaseUniqueName)
      && isSnapshotTime(snapshot.capturedAtUtc)
      && Array.isArray(snapshot.pdbs) && Array.isArray(snapshot.physicalDestinations),
    `${phase} requires two CDB root snapshots`);
  }
  requireCondition(primary.role === 'PRIMARY' && primary.openMode === 'READ WRITE',
    `${phase} primary is not open for writes`);
  requireCondition(standby.role === 'PHYSICAL STANDBY' && readOnlyModes.has(standby.openMode),
    `${phase} peer is not a physical standby`);
  requireCondition(primary.databaseId === standby.databaseId
    && !equalName(primary.databaseUniqueName, standby.databaseUniqueName),
  `${phase} snapshots do not identify two members of one database`);
  const primaryPdb = findPdb(primary, pdbName, `${phase} primary`);
  const standbyPdb = findPdb(standby, pdbName, `${phase} standby`);
  requireCondition(primaryPdb.openMode === 'READ WRITE' && primaryPdb.restricted === 'NO',
    `${phase} primary PDB does not accept normal writes`);
  requireCondition(equalName(primaryPdb.guid, standbyPdb.guid) && readOnlyModes.has(standbyPdb.openMode),
    `${phase} standby does not contain the same read-only or mounted PDB`);
  requireCondition(primary.physicalDestinations.some(destination =>
    equalName(destination?.databaseUniqueName, standby.databaseUniqueName)
    && destination.status === 'VALID' && destination.gapStatus === 'NO GAP'
    && managedModes.has(destination.recoveryMode)),
  `${phase} primary has no valid no-gap managed redo destination for this peer`);
  return primaryPdb.guid;
}

function readLagSample(standby, source, name, phase) {
  requireCondition(Array.isArray(standby.redoLag), `${phase} standby is missing redo lag samples`);
  const matches = standby.redoLag.filter(sample =>
    sample?.name === name && equalName(sample.sourceDatabaseUniqueName, source));
  requireCondition(matches.length === 1, `${phase} standby must have one ${name} sample from ${source}`);
  const [sample] = matches;
  const datum = lagTimeOrder(sample.datumTime);
  const computed = lagTimeOrder(sample.timeComputed);
  requireCondition(typeof sample.value === 'string' && lagInterval.test(sample.value)
    && Number.isFinite(datum) && computed >= datum, `${phase} standby has an invalid ${name} sample from ${source}`);
  return { datum, computed, value: sample.value };
}

function verifyLagAdvance(first, last, source, name, phase) {
  const previous = readLagSample(first, source, name, phase);
  const current = readLagSample(last, source, name, phase);
  requireCondition(current.datum > previous.datum && current.computed > previous.computed,
    `${phase} standby ${name} datum did not advance for ${source}`);
  return current.value;
}

function verifyRedoAdvance(primary, first, last, phase) {
  requireCondition(equalName(first.databaseUniqueName, last.databaseUniqueName),
    `${phase} standby observations identify different members`);
  requireCondition(Date.parse(last.capturedAtUtc) > Date.parse(first.capturedAtUtc),
    `${phase} standby observations must be strictly chronological`);
  const source = primary.databaseUniqueName;
  const transportLag = verifyLagAdvance(first, last, source, 'transport lag', phase);
  const applyLag = verifyLagAdvance(first, last, source, 'apply lag', phase);
  const firstStart = localTimeOrder(first.redoApply?.recoveryStartedAt);
  const lastStart = localTimeOrder(last.redoApply?.recoveryStartedAt);
  const firstApplied = localTimeOrder(first.redoApply?.lastAppliedRedoAt);
  const lastApplied = localTimeOrder(last.redoApply?.lastAppliedRedoAt);
  requireCondition(Number.isFinite(firstStart) && firstStart === lastStart,
    `${phase} standby must have the same media recovery start in both observations`);
  requireCondition(lastApplied > firstApplied, `${phase} standby last applied redo did not advance`);
  return { source, standby: last.databaseUniqueName, transportLag, applyLag, lastAppliedRedoAt: last.redoApply.lastAppliedRedoAt };
}

/** 核对角色互换和备库连续接收、应用 redo 的证据。业务回执和 RPO/RTO 由联合恢复演练另行验收。 */
export function verifyOracleRoleTransition(pdbName, beforePrimary, beforeFirst, beforeLast, afterPrimary, afterFirst, afterLast) {
  requireCondition(typeof pdbName === 'string' && identifier.test(pdbName), 'PDB name is invalid');
  const originalPdb = verifyPair(beforePrimary, beforeFirst, pdbName, 'Before transition');
  verifyPair(beforePrimary, beforeLast, pdbName, 'Before transition');
  const recoveredPdb = verifyPair(afterPrimary, afterFirst, pdbName, 'After transition');
  verifyPair(afterPrimary, afterLast, pdbName, 'After transition');
  requireCondition(beforePrimary.databaseId === afterPrimary.databaseId
    && equalName(originalPdb, recoveredPdb)
    && equalName(beforePrimary.databaseUniqueName, afterFirst.databaseUniqueName)
    && equalName(beforeLast.databaseUniqueName, afterPrimary.databaseUniqueName),
  'The two database members did not exchange roles');
  // 每个成员用自身的 UTC 时钟核对采样顺序，避免把旧快照当作切换证据。
  requireCondition(Date.parse(beforePrimary.capturedAtUtc) < Date.parse(afterFirst.capturedAtUtc)
    && Date.parse(beforeLast.capturedAtUtc) < Date.parse(afterPrimary.capturedAtUtc),
  'After-transition snapshots must follow the corresponding before snapshots');
  return {
    databaseId: beforePrimary.databaseId,
    pdb: pdbName.toUpperCase(),
    formerPrimary: beforePrimary.databaseUniqueName,
    currentPrimary: afterPrimary.databaseUniqueName,
    roleTransitionVerified: true,
    redoProgress: {
      before: verifyRedoAdvance(beforePrimary, beforeFirst, beforeLast, 'Before transition'),
      after: verifyRedoAdvance(afterPrimary, afterFirst, afterLast, 'After transition')
    }
  };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [pdbName, ...files] = process.argv.slice(2);
  if (!pdbName || files.length !== 6) {
    process.stderr.write('Usage: node Verify-RoleTransition.mjs PDB BEFORE_PRIMARY BEFORE_STANDBY_FIRST BEFORE_STANDBY_LAST AFTER_PRIMARY AFTER_STANDBY_FIRST AFTER_STANDBY_LAST\n');
    process.exitCode = 2;
  } else {
    try {
      const snapshots = files.map(file => {
        try { return JSON.parse(readFileSync(file, 'utf8').replace(/^\uFEFF/, '')); }
        catch { throw new Error('Could not read one of the six Oracle topology snapshots'); }
      });
      const evidence = verifyOracleRoleTransition(pdbName, ...snapshots);
      process.stdout.write(`${JSON.stringify(evidence)}\n`);
    } catch (error) {
      process.stderr.write(`${error.message}\n`);
      process.exitCode = 1;
    }
  }
}
