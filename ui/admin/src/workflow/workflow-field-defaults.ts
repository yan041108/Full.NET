import type { WorkflowFormField } from '@fullnet/client-contracts';

export type FieldAccess = Record<string, string>;
export const fieldModes = ['hidden', 'readOnly', 'editable', 'required'] as const;
const ccTypes = new Set(['text', 'textarea', 'integer', 'decimal', 'money', 'date', 'time', 'datetime',
  'radio', 'select', 'checkbox', 'switch', 'subtable']);

export function canShare(field: WorkflowFormField): boolean {
  return ccTypes.has(field.fieldTypeKey);
}

/** 替换表单版本时保留已失效的配置，直到设计者明确移除，避免意外恢复默认可见。 */
export function staleFieldKeys(fields: readonly WorkflowFormField[], grants: FieldAccess, cc: boolean): string[] {
  const known = new Map(fields.map(field => [field.fieldKey, field]));
  return Object.keys(grants).filter(key => {
    const field = known.get(key);
    return !field || cc && grants[key] !== 'hidden' && !canShare(field);
  });
}

/** 两个范围分别持久化，继承时不把全局值复制成节点覆盖项。 */
export function readFieldDefaults(value: unknown, cc: boolean): FieldAccess {
  if (value === undefined) return {};
  if (!value || typeof value !== 'object' || Array.isArray(value) || Object.keys(value).length > 256 ||
    Object.entries(value).some(([key, mode]) => !/^[A-Za-z][A-Za-z0-9_.-]{0,63}$/u.test(key) ||
      ['constructor', 'prototype', '__proto__'].includes(key.toLowerCase()) ||
      !fieldModes.some(item => item === mode) || cc && mode !== 'hidden' && mode !== 'readOnly')) {
    throw new Error('client.invalid_workflow_definition_draft');
  }
  return { ...value } as FieldAccess;
}
