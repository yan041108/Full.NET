/**
 * 将官方组合根投影为应用预设的静态模块引用闭包。
 */
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { buildPresetMigrationInventory } from './framework-manifest-utils.mjs';

const COMPOSITION_ROOT = 'src/Composition/Full.NET.Composition';
const CATALOG = `${COMPOSITION_ROOT}/FullNetModuleCatalog.cs`;
const SELECTION = `${COMPOSITION_ROOT}/FullNetModuleSelection.cs`;
const PROJECT = `${COMPOSITION_ROOT}/Full.NET.Composition.csproj`;

// 联合注册必须声明所有实现依赖。整块裁剪避免依赖方法名、注释或 C# 语句布局。
function projectCatalog(source, selected) {
  const available = [...source.matchAll(/^\s*new ([A-Za-z0-9]+)Module\(\),\s*$/gm)].map(match => match[1]);
  const official = new Set(available);
  if (official.size !== available.length) throw new Error('Duplicate module registration in Composition');
  for (const module of selected) {
    if (!official.has(module)) throw new Error('Preset module is absent from Composition: ' + module);
  }
  const regions = [];
  const result = source.split(/\r?\n/).filter(line => {
    const region = /^\s*#region\s+FullNetModules\b(.*)$/.exec(line);
    if (region) {
      const names = region[1].trim().split(/\s+/);
      if (names.some(name => !official.has(name)) || new Set(names).size !== names.length) {
        throw new Error('Invalid Composition dependency: ' + region[1]);
      }
      regions.push(names.every(name => selected.has(name)));
      return false;
    }
    if (/^\s*#region\b/.test(line)) regions.push(null);
    if (/^\s*#endregion\b/.test(line)) {
      if (!regions.length) throw new Error('Unexpected Composition endregion');
      if (regions.pop() !== null) return false;
    }
    if (regions.includes(false)) return false;
    const using = /^using Full\.NET\.Modules\.([A-Za-z0-9]+);$/.exec(line);
    const instance = /^\s*new ([A-Za-z0-9]+)Module\(\),\s*$/.exec(line);
    return !(using || instance) || selected.has((using ?? instance)[1]);
  }).join('\n');
  if (regions.length) throw new Error('Unclosed Composition region');
  // 新增工厂或模式匹配时，缺失依赖声明须在创建或升级写盘前失败。
  for (const name of official) {
    if (!selected.has(name) && new RegExp('\\b' + name + 'Module\\b').test(result)) {
      throw new Error('Unselected implementation remains in Composition: ' + name);
    }
  }
  return result.replace('Composition 项目引用全部实现', 'Composition 项目引用预设实现');
}

function projectSelection(source, selected) {
  const marker = 'public static readonly IReadOnlyList<string> OfficialModuleNames =';
  const start = source.indexOf(marker);
  const end = source.indexOf('];', start);
  if (start < 0 || end < 0) throw new Error('Cannot locate official module name list');
  const listStart = start + marker.length;
  const original = source.slice(listStart, end);
  const available = [...original.matchAll(/"([A-Za-z0-9]+)"/g)].map((match) => match[1]);
  for (const module of selected) {
    if (!available.includes(module)) throw new Error('Preset module is absent from official names: ' + module);
  }
  if (new Set(available).size !== available.length ||
      !/^\s*\[\s*"[A-Za-z][A-Za-z0-9]*"(?:\s*,\s*"[A-Za-z][A-Za-z0-9]*")*\s*,?\s*$/u.test(original)) {
    throw new Error('Invalid official Composition declaration');
  }
  // 同一行可有多个成员，按名称筛选后重新写出，不能让行首模块决定其他成员的去留。
  const projected = '\n    [\n' + available.filter(name => selected.has(name))
    .map(name => '        "' + name + '",\n').join('') + '    ';
  const contractMarker = 'private static readonly IReadOnlyList<string> ContractModuleNames = OfficialModuleNames;';
  if (source.split(contractMarker).length !== 2) throw new Error('Cannot locate official contract module names');
  // 可选契约生产者允许缺席，但可启用实现必须保持预设的静态闭包。
  const withContractNames = source.replace(contractMarker,
    'private static readonly IReadOnlyList<string> ContractModuleNames =' + original + '];');
  return withContractNames.slice(0, listStart) + projected + withContractNames.slice(end);
}

function projectProject(source, selected) {
  const referenced = new Set();
  const projected = source.split(/\r?\n/).filter((line) => {
    const module = /Full\.NET\.Modules\.([A-Za-z0-9]+)(?:\.Contracts)?[\\/]Full\.NET\.Modules\./.exec(line)?.[1];
    if (module) {
      if (!selected.has(module)) return false;
      if (!line.includes('.Contracts.csproj')) referenced.add(module);
    }
    if (!selected.has('Ai') && line.includes('Full.NET.AI.Providers.')) return false;
    return true;
  }).join('\n');
  for (const module of selected) {
    if (!referenced.has(module)) throw new Error('Preset module has no Composition project reference: ' + module);
  }
  return projected;
}

export function projectCompositionSource({ catalog, selection, project }, modules) {
  const selected = new Set(modules);
  if (selected.size !== modules.length || !selected.has('Identity')) {
    throw new Error('Preset module list is invalid');
  }
  return {
    catalog: projectCatalog(catalog, selected),
    selection: projectSelection(selection, selected),
    project: projectProject(project, selected),
  };
}

export function projectPresetComposition(appRoot, preset, modules) {
  const frameworkRoot = join(appRoot, 'framework', 'fullnet');
  const files = { catalog: CATALOG, selection: SELECTION, project: PROJECT };
  const sources = Object.fromEntries(Object.entries(files).map(([name, relative]) =>
    [name, readFileSync(join(frameworkRoot, relative), 'utf8')]));
  const projected = projectCompositionSource(sources, modules);
  const manifest = JSON.parse(readFileSync(join(appRoot, 'framework-manifest.json'), 'utf8'));
  for (const [name, relative] of Object.entries(files)) {
    const content = projected[name];
    writeFileSync(join(frameworkRoot, relative), content, 'utf8');
    manifest.managedFiles[relative] = createHash('sha256').update(content).digest('hex');
  }
  manifest.projectedPreset = preset;
  if (!manifest.migrationInventory?.scripts?.length) {
    throw new Error('Framework manifest migration inventory is missing');
  }
  manifest.migrationInventory = buildPresetMigrationInventory(manifest.migrationInventory, preset, modules);
  const encoded = JSON.stringify(manifest, null, 2) + '\n';
  writeFileSync(join(appRoot, 'framework-manifest.json'), encoded, 'utf8');
  writeFileSync(join(frameworkRoot, 'framework-manifest.json'), encoded, 'utf8');
}
