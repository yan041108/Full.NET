import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { mkdirSync, existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { selectControls, fingerprint } from '../../scripts/testing/run-capability-controls.mjs';

const matrix = JSON.parse(readFileSync('eng/testing/security-controls.json', 'utf8'));
test('security controls link implementation, precise test, scope and remaining work', () => {
  assert.equal(new Set(matrix.controls.map(row => row.id)).size, matrix.controls.length);
  for (const key of ['identity','session','authorization','tenancy','files','keys','outbound','audit','dependencies','artifact'])
    assert.ok(matrix.controls.some(row => row.id === key));
  for (const row of matrix.controls) {
    assert.ok(existsSync(row.implementation), row.implementation);
    const source = readFileSync(row.testFile, 'utf8');
    assert.ok(source.includes(row.method + '('), row.method);
    assert.ok(row.remaining && row.minimum > 0 && row.providers.length);
    assert.match(row.chapter, /^V[0-9]+$/);
    for (const provider of row.providers)
      if (provider !== 'None') assert.ok(source.includes('DatabaseProvider.' + provider));
  }
});

function evaluate(t, change = () => {}, enforce = false, customRows, outcome = "Failed") {
  const dir = mkdtempSync(join(tmpdir(), 'fn-evidence-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const rows = customRows ?? [['session','Passed','session'],['identity','Passed','handoff (SqlServer)'],
    ['identity','NotExecuted','handoff (MySql)'],['audit','Failed','capture'],['files','Passed','list (true)']];
  const tag = (entry, i) => {
    const row = matrix.controls.find(item => item.id === entry[0]);
    return '<UnitTest id="' + i + '"><TestMethod className="' + row.testFile.slice(6, -3).replaceAll('/', '.') +
      '" name="' + row.method + '"/></UnitTest>';
  };
  const trx = '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><TestDefinitions>' +
    rows.map(tag).join('') + '</TestDefinitions><Results>' + rows.map(([, outcome, name], i) =>
      '<UnitTestResult testId="' + i + '" testName="' + name + '" outcome="' + outcome + '"/>').join('') +
    '</Results><ResultSummary outcome="' + outcome + '"><Counters total="' + rows.length + '"/></ResultSummary></TestRun>';
  writeFileSync(join(dir, 'selection.trx'), trx);
  const sha = 'a'.repeat(64);
  const receipt = {schemaVersion: 1, candidateSha256: sha, runtime: 'Jit', client: 'DotNetTests',
    reports: [{file: 'selection.trx', sha256: createHash('sha256').update(trx).digest('hex')}]};
  change(receipt);
  writeFileSync(join(dir, 'run.json'), JSON.stringify(receipt));
  return spawnSync('pwsh', ['-NoProfile','-NonInteractive','-File','eng/testing/Measure-CapabilityEvidence.ps1',
    '-CandidateSha256', sha,'-Receipt',join(dir,'run.json'), ...(enforce ? ['-RequireAll'] : [])],
    { encoding: 'utf8', windowsHide: true, timeout: 15000 });
}

test('TRX binds outcomes to exact method and database without promoting other capabilities', t => {
  const result = evaluate(t);
  assert.equal(result.status, 0, result.stderr);
  const report = JSON.parse(result.stdout);
  const status = (id, provider = 'None') => report.results.find(r => r.control === id && r.provider === provider).status;
  assert.equal(status('session'), 'Passed');
  assert.equal(status('identity','SqlServer'), 'Passed');
  assert.equal(status('identity','MySql'), 'Skipped');
  assert.equal(status('files'), 'Incomplete');
  assert.equal(status('audit'), 'Failed');
  assert.equal(status('keys','SqlServer'), 'NotRun');
  assert.equal(report.allSelectedChecksPassed, false);
  assert.equal(report.capacity, 'Capacity-not-verified');
  assert.equal(report.recovery, 'NotEvaluated');
});
test('strict check rejects missing evidence and skips', t => {
  const result = evaluate(t, r => { r.reports = []; }, true);
  assert.equal(result.status, 1, result.stderr);
  assert.ok(JSON.parse(result.stdout).results.every(r => r.status === 'NotRun'));
});
for (const [reason, change] of [
  ['candidate', r => { r.candidateSha256 = 'b'.repeat(64); }],
  ['digest', r => { r.reports[0].sha256 = 'c'.repeat(64); }],
  ['duplicate', r => r.reports.push(r.reports[0])],
  ['runtime', r => { r.runtime = 'NativeAot'; }],
]) test('rejects wrong ' + reason, t => {
  const result = evaluate(t, change);
  assert.equal(result.status, 1, result.stderr);
  assert.equal(result.stdout, '');
});

function successfulSelection() {
  return matrix.controls.flatMap(row => row.providers.flatMap(provider =>
    (row.arguments ?? [provider]).map(value => [row.id, 'Passed', row.method + (value === 'None' ? '' : ' (' + value + ')')])));
}

test('only a complete successful selection closes all declared checks', t => {
  const result = evaluate(t, undefined, true, successfulSelection(), 'Completed');
  assert.equal(result.status, 0, result.stderr);
  const report = JSON.parse(result.stdout);
  assert.equal(report.runSucceeded, true);
  assert.equal(report.allSelectedChecksPassed, true);
  assert.equal(report.capacity, 'Capacity-not-verified');
});
test('duplicate boolean rows and ambiguous providers cannot fill missing cases', t => {
  const rows = successfulSelection();
  rows.find(row => row[2].endsWith('(false)'))[2] = 'retry (True)';
  rows.find(row => row[0] === 'identity' && row[2].endsWith('(MySql)'))[2] = 'handoff (SqlServer, MySql)';
  const result = evaluate(t, undefined, true, rows, 'Completed');
  assert.equal(result.status, 1, result.stderr);
  const { results } = JSON.parse(result.stdout);
  assert.equal(results.find(row => row.control === 'files').status, 'Incomplete');
  assert.equal(results.find(row => row.control === 'identity' && row.provider === 'MySql').status, 'NotRun');
});
test('inconclusive run cannot certify passing method rows', t => {
  const result = evaluate(t, undefined, true, successfulSelection(), 'Inconclusive');
  assert.equal(result.status, 1, result.stderr);
  assert.equal(JSON.parse(result.stdout).runSucceeded, false);
  assert.equal(JSON.parse(result.stdout).allSelectedChecksPassed, false);
});

test('exact selection stays within the requested boundary and counts all data rows', () => {
  const unit = selectControls(matrix, 'unit');
  assert.equal(unit.length, 1);
  assert.equal(unit[0].project, 'Full.NET.UnitTests');
  assert.equal(unit[0].minimum, 8);
  assert.ok(unit[0].cases.every(name => name.startsWith('FullyQualifiedName=Full.NET.UnitTests.')));
  const all = selectControls(matrix, 'controls');
  assert.equal(all.length, 3);
  assert.equal(all.reduce((sum, group) => sum + group.minimum, 0), 13);
  assert.throws(() => selectControls(matrix, 'suite'));
});

test('candidate fingerprint changes with the selected test or a resolved assembly', t => {
  const dir = mkdtempSync(join(tmpdir(), 'fn-control-selection-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const unit = selectControls(matrix, 'unit');
  const release = join(dir, 'bin', unit[0].project, 'release');
  mkdirSync(release, { recursive: true });
  assert.throws(() => fingerprint(dir, unit), /缺少候选/);
  const assembly = join(release, unit[0].project + '.dll');
  writeFileSync(assembly, 'first');
  const first = fingerprint(dir, unit);
  writeFileSync(assembly, 'second');
  const second = fingerprint(dir, unit);
  assert.notEqual(first, second);
  writeFileSync(join(release, 'Full.NET.Abstractions.dll'), 'third');
  assert.notEqual(second, fingerprint(dir, unit));
});
