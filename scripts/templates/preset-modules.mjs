import { presetModules } from './module-presets.mjs';

export const PRESET_MODULE_CLOSURE = presetModules;
export const VALID_PRESETS = Object.freeze(Object.keys(PRESET_MODULE_CLOSURE));
export const OWNER_KEY_PATTERN = /^[a-z][a-z0-9]{1,11}$/;
export const RESERVED_OWNER_KEYS = new Set(['fn', 'sys']);
export function resolvePresetModules(preset) {
  const key = preset.toLowerCase();
  if (!VALID_PRESETS.includes(key)) throw new Error('Unknown preset: ' + preset);
  return PRESET_MODULE_CLOSURE[key];
}
export function validateOwnerKey(ownerKey) {
  if (!OWNER_KEY_PATTERN.test(ownerKey)) throw new Error('Invalid owner-key');
  if (RESERVED_OWNER_KEYS.has(ownerKey)) throw new Error('Reserved owner-key');
}
