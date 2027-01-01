import { readWorkflowConnector, type WorkflowConnectorConfiguration } from './workflow-connector';

export const listenerChannels = ['inbox', 'email', 'sms', 'dingtalk', 'wecom', 'wechat_miniprogram'] as const;
export function listenerAction(channel: typeof listenerChannels[number]) {
  return channel === 'inbox' ? 'notify.initiator' as const : `notify.initiator.${channel}` as const;
}
export interface WorkflowActivityListener {
  listenerKey: string;
  enabled?: boolean;
  connector?: WorkflowConnectorConfiguration;
  eventKey: 'continued' | 'created' | 'assigned' | 'completed' | 'rejected';
  actionKey: ReturnType<typeof listenerAction> | 'webhook.activity' | 'connector.sync';
  actionVersion: 1;
}

/** 同步监听不能扩大父节点显式授予的读写范围。 */
export function allowsListenerField(grants: unknown, key: string, output: boolean): boolean {
  if (grants === undefined) return true;
  if (!grants || typeof grants !== 'object' || Array.isArray(grants)) return false;
  if (!Object.hasOwn(grants, key)) return true;
  const mode = (grants as Record<string, unknown>)[key];
  return mode === 'editable' || mode === 'required' || (!output && mode === 'readOnly');
}

/** 只接纳服务端已注册的固定版本动作，来源脚本和未知属性不能被静默丢弃。 */
export function readWorkflowActivityListeners(value: unknown, copyNode = false, grants?: unknown): WorkflowActivityListener[] {
  const invalid = () => { throw new Error('client.invalid_workflow_activity_listeners'); };
  if (!Array.isArray(value) || value.length > 8) return invalid();
  const keys = new Set<string>();
  return value.map((item: unknown) => {
    if (typeof item !== 'object' || item === null || Array.isArray(item)) return invalid();
    const row = item as Record<string, unknown>;
    const hasEnabled = Object.hasOwn(row, 'enabled');
    const synchronous = row.actionKey === 'connector.sync';
    if (Object.keys(row).length !== (hasEnabled ? 5 : 4) + (synchronous ? 1 : 0) || (hasEnabled && typeof row.enabled !== 'boolean') ||
      Object.keys(row).some(key => !['listenerKey', 'eventKey', 'actionKey', 'actionVersion', 'enabled', 'connector'].includes(key)) ||
      typeof row.listenerKey !== 'string' || !/^[A-Za-z][A-Za-z0-9_.-]{0,63}$/.test(row.listenerKey) || keys.has(row.listenerKey) ||
      typeof row.eventKey !== 'string' || (synchronous ? row.eventKey !== 'continued' : !['created', 'assigned', 'completed', 'rejected'].includes(row.eventKey)) ||
      (copyNode && row.eventKey === 'rejected') || (row.actionKey === 'webhook.activity' ? !/^[a-z][a-z0-9_.-]{0,63}$/u.test(row.listenerKey) :
        !synchronous && !listenerChannels.some(channel => listenerAction(channel) === row.actionKey)) || row.actionVersion !== 1) return invalid();
    if (synchronous && (!row.connector || typeof row.connector !== 'object' ||
      Object.keys(row.connector).some(key => !['fieldPolicies', 'connectorPolicy'].includes(key)))) return invalid();
    if (!synchronous && Object.hasOwn(row, 'connector')) return invalid();
    const connector = synchronous ? readWorkflowConnector(row.connector) : undefined;
    if (connector && (Object.values(connector.connectorPolicy.inputFields).some(key => !allowsListenerField(grants, key, false)) ||
      Object.keys(connector.connectorPolicy.outputFields).some(key => !allowsListenerField(grants, key, true)))) return invalid();
    keys.add(row.listenerKey);
    return { ...(connector ? { connector } : {}), ...(hasEnabled ? { enabled: row.enabled === true } : {}), listenerKey: row.listenerKey, eventKey: row.eventKey as WorkflowActivityListener['eventKey'], actionKey: row.actionKey as WorkflowActivityListener['actionKey'], actionVersion: 1 };
  });
}
