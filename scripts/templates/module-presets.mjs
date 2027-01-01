import { readFileSync } from 'node:fs';

// 应用分发只开放这四个产品预设，模块成员和顺序以运行时只读声明为准。
const packagedPresets = ['Minimal', 'Platform', 'Saas', 'Enterprise'];
export function readCompositionMetadata(selection) {
  function list(member) {
    const matches = [...selection.matchAll(new RegExp('\\b' + member + '\\s*=\\s*\\[([^\\]]*)\\]\\s*;', 'gu'))];
    if (matches.length !== 1) throw new Error('Missing or duplicate Composition declaration: ' + member);
    const body = matches[0][1];
    if (!/^\s*"[A-Za-z][A-Za-z0-9]*"(?:\s*,\s*"[A-Za-z][A-Za-z0-9]*")*\s*,?\s*$/u.test(body)) {
      throw new Error('Invalid static module list: ' + member);
    }
    const names = [...body.matchAll(/"(\w+)"/gu)].map(match => match[1]);
    if (new Set(names).size !== names.length || !names.includes('Identity')) {
      throw new Error('Duplicate module or missing Identity: ' + member);
    }
    return Object.freeze(names);
  }
  const official = new Set(list('OfficialModuleNames'));
  const presets = Object.freeze(Object.fromEntries(packagedPresets.map(preset => {
    const modules = list(preset + 'PresetModuleNames');
    if (modules.some(name => !official.has(name))) throw new Error('Unknown module in preset ' + preset);
    return [preset.toLowerCase(), modules];
  })));
  return { officialModules: Object.freeze([...official]), presetModules: presets };
}

export const { presetModules, officialModules } = readCompositionMetadata(readFileSync(
  new URL('../../src/Composition/Full.NET.Composition/FullNetModuleSelection.cs', import.meta.url), 'utf8'));
