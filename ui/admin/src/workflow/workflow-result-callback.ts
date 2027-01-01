import type { WorkflowFormField } from '@fullnet/client-contracts';
export interface WorkflowResultOptions { accepted: string; rejected: string }

/** 选择项按固定值匹配，不从显示顺序或“同意”等翻译推断。 */
export function readResultOptions(config: Record<string, unknown>, kind: string): WorkflowResultOptions | undefined {
  if (!Object.hasOwn(config, 'resultCallbackOptions')) return undefined;
  const raw = config.resultCallbackOptions as Record<string, unknown>;
  if (!['human.approval', 'human.group_approval'].includes(kind) || !Object.hasOwn(config, 'resultCallbackFieldKey') ||
    !raw || typeof raw !== 'object' || Array.isArray(raw) || Object.keys(raw).length !== 2 ||
    !Object.hasOwn(raw, 'accepted') || !Object.hasOwn(raw, 'rejected') ||
    typeof raw.accepted !== 'string' || !raw.accepted.trim() || typeof raw.rejected !== 'string' ||
    !raw.rejected.trim() || raw.accepted === raw.rejected) throw new Error('client.invalid_workflow_result_callback');
  return { accepted: raw.accepted, rejected: raw.rejected };
}

/** 最终结果只能写入已授权的开关或审批单选字段。 */
export function readWorkflowResultCallback(config: Record<string, unknown>, kind: string, fields?: readonly WorkflowFormField[]): string | undefined {
  const mapping = readResultOptions(config, kind);
  if (!Object.hasOwn(config, 'resultCallbackFieldKey')) return undefined;
  const invalid = (): never => { throw new Error('client.invalid_workflow_result_callback'); };
  const key = config.resultCallbackFieldKey; const grants = config.fieldPolicies;
  if (!['human.approval', 'human.group_approval', 'human.task', 'human.vote', 'human.claim', 'process.subprocess'].includes(kind) || typeof key !== 'string' ||
    !/^[A-Za-z][A-Za-z0-9_.-]{0,63}$/u.test(key) || ['__proto__', 'prototype', 'constructor'].includes(key) ||
    !grants || typeof grants !== 'object' || Array.isArray(grants) || !Object.hasOwn(grants, key)) return invalid();
  const access = (grants as Record<string, unknown>)[key]; if (access !== 'editable' && access !== 'required') return invalid();
  if (fields !== undefined) {
    const matches = fields.filter(field => field.fieldKey === key);
    if (matches.length !== 1) return invalid();
    const field = matches[0]!;
    if (!mapping && field.fieldTypeKey !== 'switch') return invalid();
    if (mapping) {
      const options = field.constraints.options;
      if (!['radio', 'select'].includes(field.fieldTypeKey) || !Array.isArray(options) ||
        !options.includes(mapping.accepted) || !options.includes(mapping.rejected)) return invalid();
    }
  }
  return key;
}
