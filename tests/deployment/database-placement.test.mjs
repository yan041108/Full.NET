import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { readQueryDependencies, renderDatabaseDependencies, verifyDatabasePlacement } from '../../eng/deploy/Verify-DatabasePlacement.mjs';
import { officialModules, presetModules } from '../../scripts/templates/module-presets.mjs';

test('compiled dependencies match all registered queries and collapse repeated module pairs', () => {
  const source = readFileSync(new URL('../../src/Composition/Full.NET.Composition/ModuleDatabaseDependencies.g.cs', import.meta.url), 'utf8');
  assert.equal(source.replaceAll('\r\n', '\n'), renderDatabaseDependencies());
  const entry = { sourceModule: 'Organization', dependencies: [{ module: 'Identity' }], statementName: 'one' };
  const document = { schemaVersion: 1, entries: [entry, { ...entry, statementName: 'two' }] };
  assert.equal(readQueryDependencies(document).length, 2);
  assert.equal(renderDatabaseDependencies(document).match(/RequireSameGroup\(groups,/gu).length, 1);
});

test('malformed catalog inputs fail before generating a partial constraint set', () => {
  const entry = { sourceModule: 'Organization', dependencies: [{ module: 'Identity' }], statementName: 'one' };
  for (const change of [{ sourceModule: 'Unknown' }, { statementName: '  ' }, { dependencies: [] },
    { dependencies: [{ module: 'Organization' }] }, { dependencies: [{ module: 'Unknown' }] }])
    assert.throws(() => renderDatabaseDependencies({ schemaVersion: 1, entries: [{ ...entry, ...change }] }));
  assert.throws(() => renderDatabaseDependencies({ schemaVersion: 1, entries: [entry, entry] }));
});

function fixture(modules = officialModules) {
  return {
    schemaVersion: 1, provider: 'SqlServer',
    api: { maximum: 9, surge: 1, draining: 1 },
    worker: { maximum: 8, surge: 1, draining: 1 },
    instances: [{ name: 'local', total: 580, migration: 20, operations: 20 }],
    groups: [{ name: 'core', modules: [...modules], replicas: [],
      primary: { name: 'core-write', instance: 'local', apiPool: 40, workerPool: 10 } }],
  };
}

function move(input, module, instance = 'local') {
  input.groups[0].modules = input.groups[0].modules.filter(item => item !== module);
  input.groups.push({ name: 'isolated', modules: [module], replicas: [],
    primary: { name: 'second-write', instance, apiPool: 2, workerPool: 1 } });
}

for (const [preset, modules] of Object.entries({ all: officialModules, ...presetModules })) {
  test('single database covers compiled ' + preset, () => {
    const result = verifyDatabasePlacement(fixture(modules), preset);
    assert.equal(result.instances.local.used, 580);
    assert.equal(result.modules, modules.length);
    assert.equal(result.runtimeVerified, false);
    if (modules.includes('Organization')) assert.ok(result.coLocationChecks > 0);
  });
}

test('same instance shares pool budget even across database groups and replicas', () => {
  const input = fixture();
  move(input, 'Notifications');
  assert.throws(() => verifyDatabasePlacement(input, 'all'), /612\/580/);
  input.instances[0].total = 612;
  input.groups[1].replicas.push({ name: 'second-read', instance: 'local', apiPool: 1, workerPool: 1 });
  assert.throws(() => verifyDatabasePlacement(input, 'all'), /633\/612/);
  input.instances[0].total = 633;
  assert.equal(verifyDatabasePlacement(input, 'all').instances.local.pools, 3);
});

test('independent instance reserves cannot offset another instance deficit', () => {
  const input = fixture();
  input.instances.push({ name: 'second', total: 34, migration: 1, operations: 1 });
  move(input, 'Notifications', 'second');
  assert.equal(verifyDatabasePlacement(input, 'all').instances.second.used, 34);
  input.instances[0].total = 10000;
  input.instances[1].total--;
  assert.throws(() => verifyDatabasePlacement(input, 'all'), /34\/33/);
});

test('Organization and Identity require the same database even on one physical instance', () => {
  const input = fixture();
  move(input, 'Identity');
  assert.throws(() => verifyDatabasePlacement(input, 'all'), /同库/);
});

for (const [reason, change] of Object.entries({
  unknown: x => x.groups[0].modules.push('Unknown'),
  duplicate: x => x.groups[0].modules.push('Identity'),
  missing: x => x.groups[0].modules.pop(),
  credentials: x => { x.groups[0].primary.connectionString = 'fixture'; },
  alias: x => x.groups[0].replicas.push(x.groups[0].primary),
  provider: x => { x.groups[0].primary.provider = 'Oracle'; },
  invalidProvider: x => { x.provider = 'Unknown'; },
  unsafe: x => { x.worker.maximum = Number.MAX_SAFE_INTEGER; },
  draining: x => { x.api.draining = 0; },
  instance: x => { x.groups[0].primary.instance = 'unknown'; },
})) test('rejects ' + reason, () => {
  const input = fixture();
  change(input);
  assert.throws(() => verifyDatabasePlacement(input, 'all'));
});
