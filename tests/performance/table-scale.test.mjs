import assert from 'node:assert/strict';
import test from 'node:test';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { inboxFixtureBatches, planTableScale, rowLevels } from '../../eng/load/table-scale.mjs';

function planning(target = 1_000_000) {
  const rows = rowLevels[rowLevels.indexOf(target) - 1];
  const candidate = 'a'.repeat(64);
  return { provider: 'MySql', candidate, target,
    sample: { rows, provider: 'MySql', candidate, completed: true, correct: true, budgetPassed: true,
      bytes: { table: rows * 512, indexes: rows * 192, log: rows * 256, staging: rows * 64, backup: rows * 1024 } },
    allocation: { table: 'db', indexes: 'db', log: 'db', staging: 'db', backup: 'archive' },
    volumes: {
      db: { freeBytes: target * 1024 + 1000, recoveryReserveBytes: 800, growthReserveBytes: 200 },
      archive: { freeBytes: target * 1024 + 1000, recoveryReserveBytes: 800, growthReserveBytes: 200 },
    } };
}

for (const target of rowLevels.slice(1)) {
  test('storage on each volume is checked without promoting capacity ' + target, () => {
    const input = planning(target);
    const plan = planTableScale(input);
    assert.equal(plan.rowsLoaded, 0);
    assert.equal(plan.capacity, 'Capacity-not-verified');
    assert.equal(plan.status, 'PreflightOnly');
    assert.deepEqual(plan.requirements.map(item => item.bytes), [target * 1024, target * 1024]);
    input.volumes.archive.freeBytes += 1e9;
    input.volumes.db.freeBytes--;
    assert.throws(() => planTableScale(input), /不足/);
  });
}
test('volume measurements, previous gate, database and input binding are mandatory', () => {
  for (const change of [
    x => { x.target = 100_000_000; }, x => { x.sample.correct = false; },
    x => { x.sample.budgetPassed = false; }, x => { x.sample.completed = 'true'; },
    x => { x.candidate = 'f'.repeat(64); }, x => { x.provider = 'Oracle'; },
    x => { delete x.sample.bytes.indexes; }, x => { delete x.volumes.archive; },
    x => { x.sample.bytes.log = Number.MAX_SAFE_INTEGER; }, x => { x.volumes.db.recoveryReserveBytes = 0; },
  ]) {
    const input = planning();
    change(input);
    assert.throws(() => planTableScale(input));
  }
});

for (const distribution of ['uniform', 'hot']) {
  test('bounded deterministic 100k inbox stream ' + distribution, () => {
    const spec = { rows: 100_000, batchSize: 137, distribution };
    let count = 0, previousId = '', time, ties = 0;
    const tenants = new Map();
    for (const { start, nextOffset, batch } of inboxFixtureBatches(spec)) {
      assert.equal(start, count);
      assert.ok(batch.length <= spec.batchSize);
      if (start === 137) assert.deepEqual(inboxFixtureBatches({ ...spec, after: start }).next().value.batch, batch);
      for (const row of batch) {
        assert.ok(row.id > previousId);
        assert.equal(row.id[14], '7');
        if (row.createdAtUtc === time) ties++;
        previousId = row.id;
        time = row.createdAtUtc;
        tenants.set(row.tenantId, (tenants.get(row.tenantId) ?? 0) + 1);
        count++;
      }
      assert.equal(nextOffset, count);
    }
    assert.equal(count, spec.rows);
    assert.equal(tenants.size, 100);
    assert.equal(Math.max(...tenants.values()), distribution === 'hot' ? 80_000 : 1000);
    assert.equal(ties, count - Math.ceil(count / 256));
  });
}

test('a high offset resume neither materializes nor scans the preceding rows', () => {
  const params = { rows: 100_000_000, batchSize: 137, distribution: 'hot', after: 99_999_997 };
  const result = [...inboxFixtureBatches(params)];
  assert.equal(result.length, 1);
  assert.equal(result[0].batch.length, 3);
  assert.equal(result[0].nextOffset, params.rows);
  assert.throws(() => inboxFixtureBatches({ ...params, batchSize: 1001 }).next());
  assert.throws(() => inboxFixtureBatches({ ...params, after: -1 }).next());
});

test('real database fixture only streams bounded smoke or S and refuses upgrades', () => {
  const path = fileURLToPath(new URL('../../eng/load/stream-inbox-fixture.mjs', import.meta.url));
  const run = (...args) => spawnSync(process.execPath, [path, ...args], { encoding: 'utf8', windowsHide: true });
  const sample = run('smoke');
  assert.equal(sample.status, 0, sample.stderr);
  const batches = sample.stdout.trim().split('\n').map(line => JSON.parse(line));
  assert.equal(batches.length, 10);
  assert.ok(batches.every(batch => batch.length === 100));
  assert.equal(batches.flat().filter(row => row.tenantId === batches[0][0].tenantId).length, 800);
  const uniform = run('smoke', 'uniform');
  assert.equal(uniform.status, 0, uniform.stderr);
  const entries = uniform.stdout.trim().split('\n').flatMap(line => JSON.parse(line));
  assert.equal(entries.length, 1000);
  assert.equal(entries.filter(row => row.tenantId === entries[0].tenantId).length, 10);
  assert.equal(entries.filter(row => row.recipientUserId === entries[0].recipientUserId).length, 1);
  for (const args of [[], ['XL'], ['S', 'extra'], ['S', 'uniform', 'extra']]) {
    const result = run(...args);
    assert.notEqual(result.status, 0);
    assert.equal(result.stdout, '');
  }
});
