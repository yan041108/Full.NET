import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import test from 'node:test';
import { projectCompositionSource } from '../../scripts/templates/project-preset-composition.mjs';
import { resolvePresetModules, VALID_PRESETS } from '../../scripts/templates/preset-modules.mjs';
import { readCompositionMetadata } from '../../scripts/templates/module-presets.mjs';
import { generateModuleDependencyGraph } from '../../eng/architecture/generate-module-dependency-graph.mjs';

const root = resolve('src/Composition/Full.NET.Composition');
const sources = {
  catalog: readFileSync(resolve(root, 'FullNetModuleCatalog.cs'), 'utf8'),
  selection: readFileSync(resolve(root, 'FullNetModuleSelection.cs'), 'utf8'),
  project: readFileSync(resolve(root, 'Full.NET.Composition.csproj'), 'utf8'),
};

test('every shipped preset contains its declared module dependencies and the graph covers official modules', async () => {
  const { modules } = await generateModuleDependencyGraph({ write: false });
  const { officialModules, presetModules } = readCompositionMetadata(sources.selection);
  assert.deepEqual(modules.map(module => module.name).sort(), [...officialModules].sort());
  const graph = new Map(modules.map(module => [module.name, module.dependencies]));
  for (const [preset, selected] of Object.entries(presetModules)) {
    for (const name of selected) {
      for (const dependency of graph.get(name)) {
        assert.ok(selected.includes(dependency), preset + ' omits ' + name + ' dependency ' + dependency);
      }
    }
  }
});

test('multiple names on one line are projected individually and preserve all contract names', () => {
  const { officialModules } = readCompositionMetadata(sources.selection);
  const compact = sources.selection.replace(/(public static readonly IReadOnlyList<string> OfficialModuleNames =)\s*\[[^\]]*\];/,
    (_, declaration) => declaration + ' ' + JSON.stringify(officialModules) + ';');
  const minimal = resolvePresetModules('minimal');
  const result = projectCompositionSource({ ...sources, selection: compact }, minimal);
  const list = member => [...result.selection.split(member + ' =')[1].split('];')[0].matchAll(/"(\w+)"/g)].map(m => m[1]);
  assert.deepEqual(list('OfficialModuleNames'), officialModules.filter(name => minimal.includes(name)));
  assert.deepEqual(list('ContractModuleNames'), officialModules);
});

test('joint registrations require all selected implementations', () => {
  const minimal = resolvePresetModules('minimal');
  for (const optional of [[], ['Growth'], ['Points'], ['Growth', 'Points']]) {
    const selected = [...minimal, ...optional];
    const result = projectCompositionSource(sources, selected);
    assert.equal(result.catalog.includes('PointsModule.AddGrowthRouting'), optional.length === 2);
    for (const name of ['Growth', 'Points']) {
      assert.equal(result.catalog.includes(name + 'Module'), selected.includes(name));
      assert.equal(result.project.includes('Full.NET.Modules.' + name + '.csproj'), selected.includes(name));
    }
  }
  const ai = projectCompositionSource(sources, [...minimal, 'Ai']);
  assert.match(ai.catalog, /AddAiProviderServices/);
  assert.match(ai.project, /Full\.NET\.AI\.Providers\.Http/);
});

test('undeclared dependencies and incomplete declarations stop projection before writing', () => {
  const minimal = resolvePresetModules('minimal');
  for (const extra of ['if (module is GrowthModule) {}', '#region FullNetModules Points',
    '#region FullNetModules Missing\n#endregion', '#region FullNetModules Ai Ai\n#endregion', '#endregion']) {
    assert.throws(() => projectCompositionSource({ ...sources, catalog: sources.catalog + '\n' + extra }, minimal),
      /Composition/);
  }
  for (const invalid of ['"Missing"', '"Identity"', 'SomeOtherList']) {
    const drift = sources.selection.replace(/(MinimalPresetModuleNames\s*=\s*\[)/u, '$1' + invalid + ',');
    assert.throws(() => readCompositionMetadata(drift), /preset|module|Identity/i);
  }
});

test('official names, implementations and project references agree for each shipped preset', () => {
  const names = source => [...source.split('OfficialModuleNames =')[1].split('];')[0]
    .matchAll(/"(\w+)"/gu)].map(match => match[1]).sort();
  for (const preset of [null, ...VALID_PRESETS]) {
    const selected = preset ? [...resolvePresetModules(preset)].sort() : names(sources.selection);
    const projected = preset ? projectCompositionSource(sources, selected) : sources;
    const factories = [...projected.catalog.matchAll(/^\s*new (\w+)Module\(\),/gmu)].map(m => m[1]).sort();
    const projects = [...projected.project.matchAll(/Full\.NET\.Modules\.(\w+)\.csproj/gu)].map(m => m[1]).sort();
    assert.deepEqual(names(projected.selection), selected);
    assert.deepEqual(factories, selected);
    assert.deepEqual(projects, selected);
    for (const name of names(sources.selection).filter(name => !selected.includes(name))) {
      assert.doesNotMatch(projected.catalog, new RegExp('\\b' + name + 'Module\\b'));
    }
  }
});

test('minimal projection reserves uninstalled official keys through the complete contract list', () => {
  const result = projectCompositionSource(sources, resolvePresetModules('minimal'));
  const available = result.selection.split('OfficialModuleNames =')[1].split('];')[0];
  const reserved = result.selection.split('ContractModuleNames =')[1].split('];')[0];
  for (const name of ['Workflow', 'Payments']) {
    assert.doesNotMatch(available, new RegExp(`"${name}"`, 'u'));
    assert.match(reserved, new RegExp(`"${name}"`, 'u'));
  }
  assert.match(result.catalog, /FullNetModuleSelection\.IsOfficialModuleName\(module\.Name\)/u);
  assert.match(result.selection, /bool IsOfficialModuleName\(string name\)\s*=>\s*ContractModuleNames\.Contains\(name, StringComparer\.Ordinal\)/u);
});

test('minimal projection excludes unselected module implementation references', () => {
  const result = projectCompositionSource(sources, resolvePresetModules('minimal'));
  for (const module of ['Identity', 'Tenancy', 'Settings', 'Organization']) {
    assert.match(result.catalog, new RegExp(`new ${module}Module\\(\\)`));
    assert.match(result.project, new RegExp(`Full\\.NET\\.Modules\\.${module}\\\\`));
  }
  assert.doesNotMatch(result.catalog, /new PaymentsModule\(\)|AddAiProviderServices/);
  assert.doesNotMatch(result.catalog, /using Full\.NET\.Agents\.|using OpenTelemetry\./u);
  assert.doesNotMatch(result.project, /Full\.NET\.Modules\.Payments\\|Full\.NET\.AI\.Providers/);
  const officialNames = result.selection.split('OfficialModuleNames =')[1].split('];')[0];
  assert.doesNotMatch(officialNames, /"Payments"/);
});

test('enterprise projection retains selected optional modules', () => {
  const result = projectCompositionSource(sources, resolvePresetModules('enterprise'));
  assert.doesNotMatch(result.catalog, /new EnterpriseRequestModule\(\)/);
  assert.doesNotMatch(result.project, /Full\.NET\.Modules\.EnterpriseRequest\.csproj/);
  assert.doesNotMatch(result.catalog, /new PaymentsModule\(\)/);
});

test('packaged preset lists match the Composition source presets', () => {
  for (const preset of VALID_PRESETS) {
    const projected = projectCompositionSource(sources, resolvePresetModules(preset));
    assert.doesNotMatch(projected.catalog, /using Full\.NET\.Agents\.|using OpenTelemetry\.|AgentExecutionTelemetry/u, preset);
    const name = preset[0].toUpperCase() + preset.slice(1);
    const block = sources.selection.split(`${name}PresetModuleNames =`)[1]?.split('];')[0];
    assert.ok(block, `missing Composition preset: ${preset}`);
    const moduleNames = [...block.matchAll(/"([A-Za-z0-9]+)"/g)].map((match) => match[1]);
    assert.deepEqual(resolvePresetModules(preset), moduleNames, `preset drift: ${preset}`);
  }
});
