import type { WorkflowVue3Node } from './workflow-vue3-adapter';

export type ConnectorLiteral = string | number | boolean;
export interface WorkflowConnectorConfiguration {
  fieldPolicies: Record<string, string>;
  connectorPolicy: {
    connectorKey: string; connectorVersion: number; inputFields: Record<string, string>;
    inputConstants?: Record<string, ConnectorLiteral>; outputFields: Record<string, string>;
    timeoutSeconds?: number; codePath?: string; acceptedCodes?: number[]; ignoredCodes?: number[]; terminateCodes?: number[];
    rejectedCodes?: number[];
    defaultCodeAction?: { action: 'ignore' | 'terminate' } | { action: 'route'; nextNodeKey: string };
    routeCodes?: { code: number; nextNodeKey: string }[];
  };
  boundConnectorHash?: string;
}
const object = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);
const key = (value: unknown): value is string => typeof value === 'string' && /^[A-Za-z][A-Za-z0-9_.-]{0,63}$/u.test(value) && !['__proto__', 'prototype', 'constructor'].includes(value);
const invalid = (): never => { throw new TypeError('client.invalid_workflow_connector'); };

const path = (value: unknown): value is string => key(value) && value.split('.').length <= 8 &&
  value.split('.').every(segment => key(segment) && !segment.includes('.'));
export const isConnectorHeader = (value: string) => value.startsWith('header.X-Workflow-');
const validInput = (value: string) => !/^header\./iu.test(value) || /^header\.X-Workflow-[A-Za-z0-9][A-Za-z0-9-]*$/u.test(value);

/** 只接纳声明的业务请求头和有限层的对象属性路径，禁用任意地址、凭据和表达式。 */
export function readWorkflowConnector(value: unknown, asynchronous = false): WorkflowConnectorConfiguration {
  if (!object(value) || !object(value.connectorPolicy) || !object(value.fieldPolicies)) return invalid();
  const policy = value.connectorPolicy;
  if (Object.keys(policy).some(name => !['connectorKey', 'connectorVersion', 'inputFields', 'inputConstants', 'outputFields', 'timeoutSeconds', 'codePath', 'acceptedCodes', 'ignoredCodes', 'terminateCodes', 'routeCodes', 'rejectedCodes', 'defaultCodeAction'].includes(name)) ||
    !key(policy.connectorKey) || policy.connectorKey.length > 64 || !Number.isSafeInteger(policy.connectorVersion) || Number(policy.connectorVersion) < 1) return invalid();
  const access: Record<string, string> = {};
  for (const [field, mode] of Object.entries(value.fieldPolicies)) {
    if (!key(field) || typeof mode !== 'string' || !['hidden', 'readOnly', 'editable', 'required'].includes(mode)) return invalid();
    access[field] = mode;
  }
  const mapping = (source: unknown, output: boolean): Record<string, string> => {
    if (!object(source) || Object.keys(source).length > 16) return invalid();
    const result: Record<string, string> = {};
    for (const [target, field] of Object.entries(source)) {
      if (!key(target) || !key(field) || (output ? !['editable', 'required'].includes(access[target] ?? '') : !access[field] || access[field] === 'hidden')) return invalid();
      if (output ? !path(field) : !validInput(target)) return invalid();
      result[target] = field;
    }
    return result;
  };
  const result: WorkflowConnectorConfiguration = { fieldPolicies: access, connectorPolicy: { connectorKey: policy.connectorKey,
    connectorVersion: Number(policy.connectorVersion), inputFields: mapping(policy.inputFields, false), outputFields: mapping(policy.outputFields, true) } };
  if (Object.hasOwn(policy, 'timeoutSeconds')) {
    if (typeof policy.timeoutSeconds !== 'number' || !Number.isInteger(policy.timeoutSeconds) ||
      policy.timeoutSeconds < 1 || policy.timeoutSeconds > 120) return invalid();
    result.connectorPolicy.timeoutSeconds = policy.timeoutSeconds;
  }
  if (Object.hasOwn(policy, 'codePath') || Object.hasOwn(policy, 'acceptedCodes')) {
    const codes = policy.acceptedCodes;
    if (!path(policy.codePath) || !Array.isArray(codes) || codes.length < 1 || codes.length > 16 ||
      new Set(codes).size !== codes.length || codes.some(code => !Number.isInteger(code) || code < -2147483648 || code > 2147483647)) return invalid();
    result.connectorPolicy.codePath = policy.codePath;
    result.connectorPolicy.acceptedCodes = [...codes];
  }
  const seen = new Set(result.connectorPolicy.acceptedCodes);
  for (const name of ['ignoredCodes', 'terminateCodes', 'rejectedCodes'] as const) {
    if (!Object.hasOwn(policy, name)) continue;
    const codes = policy[name];
    if (!result.connectorPolicy.acceptedCodes || (asynchronous && name === 'terminateCodes') ||
      !Array.isArray(codes) || codes.length < 1 || codes.length > 16) return invalid();
    for (const code of codes) {
      if (!Number.isInteger(code) || code < -2147483648 || code > 2147483647 || seen.has(code)) return invalid();
      seen.add(code);
    }
    result.connectorPolicy[name] = [...codes];
  }
  const validTarget = (key: unknown): key is string => typeof key === 'string' && /^[A-Za-z][A-Za-z0-9_.-]{0,127}$/u.test(key);
  if (Object.hasOwn(policy, 'defaultCodeAction')) {
    const rule = policy.defaultCodeAction;
    if (!result.connectorPolicy.acceptedCodes || !object(rule)) return invalid();
    if (rule.action === 'route' && !asynchronous && Object.keys(rule).length === 2 && validTarget(rule.nextNodeKey)) {
      result.connectorPolicy.defaultCodeAction = { action: 'route', nextNodeKey: rule.nextNodeKey };
    } else if (Object.keys(rule).length === 1 && (rule.action === 'ignore' || (!asynchronous && rule.action === 'terminate'))) {
      result.connectorPolicy.defaultCodeAction = { action: rule.action };
    } else return invalid();
  }
  if (Object.hasOwn(policy, 'routeCodes')) {
    const rows = policy.routeCodes;
    if (asynchronous || !result.connectorPolicy.acceptedCodes || !Array.isArray(rows) || !rows.length || rows.length > 16) return invalid();
    result.connectorPolicy.routeCodes = rows.map((row: unknown) => {
      if (!object(row) || Object.keys(row).length !== 2 || typeof row.code !== 'number' || !Number.isInteger(row.code) ||
        row.code < -2147483648 || row.code > 2147483647 || seen.has(row.code) || !validTarget(row.nextNodeKey)) return invalid();
      seen.add(row.code);
      return { code: row.code, nextNodeKey: row.nextNodeKey };
    });
  }
  if (Object.hasOwn(policy, 'inputConstants')) {
    const constants = policy.inputConstants;
    if (!object(constants) || Object.keys(constants).length + Object.keys(result.connectorPolicy.inputFields).length > 16) return invalid();
    const values: Record<string, ConnectorLiteral> = {};
    for (const [target, literal] of Object.entries(constants)) {
      if (!key(target) || !validInput(target) || Object.hasOwn(result.connectorPolicy.inputFields, target)) return invalid();
      if (isConnectorHeader(target) && (typeof literal !== 'string' || literal.trim() !== literal || !/^[ -~]{1,256}$/u.test(literal))) return invalid();
      if (typeof literal === 'boolean' || (typeof literal === 'string' && literal.length > 0 && literal.length <= 1024) ||
        (typeof literal === 'number' && Number.isSafeInteger(literal))) values[target] = literal;
      else return invalid();
    }
    result.connectorPolicy.inputConstants = values;
  }
  if (value.boundConnectorHash !== undefined) {
    if (typeof value.boundConnectorHash !== 'string' || !/^[0-9a-f]{64}$/u.test(value.boundConnectorHash)) return invalid();
    result.boundConnectorHash = value.boundConnectorHash;
  }
  return result;
}

/** 复用显式同步触发器。编辑既有后继保留标识及依赖，新插入时原有子树整体后移。 */
export function configureNextConnector(child: WorkflowVue3Node | null | undefined, value: WorkflowConnectorConfiguration,
  name: string): WorkflowVue3Node {
  const next = child?.type === 6 ? { ...child } : { id: `node-${crypto.randomUUID()}`, type: 6, nodeName: name, childNode: child ?? null };
  const { fieldPolicies, connectorPolicy } = readWorkflowConnector(value);
  const result = { ...next, fieldPolicies, connectorPolicy };
  Reflect.deleteProperty(result, 'boundConnectorHash');
  return result;
}
