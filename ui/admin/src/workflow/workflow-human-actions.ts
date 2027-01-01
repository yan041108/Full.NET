import { isWorkflowActionLabel } from '@fullnet/client-contracts';

export const workflowHumanActions = ['approve', 'reject', 'return', 'transfer', 'delegate', 'countersign', 'remind'] as const;
export const workflowTaskActions = ['complete', 'return', 'transfer', 'delegate', 'remind'] as const;
export const workflowClaimActions = ['complete', 'release', 'transfer', 'delegate', 'remind'] as const;
export const workflowVoteActions = ['vote', 'transfer', 'delegate', 'remind'] as const;
const sourceActions: Readonly<Record<string, string>> = {
  pass: 'approve', reject: 'reject', back: 'return', transfer: 'transfer', delegate: 'delegate', addSign: 'countersign', urge: 'remind'
};

/** 同时读取原版按钮数组或固定动作表，名称永远不产生权限。 */
export function readWorkflowActions(value: unknown, labels: unknown, kind = 'human.approval') {
  const invalid = (): never => { throw new Error('client.invalid_workflow_approval_policy'); };
  const known: readonly string[] = kind === 'human.claim' ? workflowClaimActions : kind === 'human.task' ? workflowTaskActions : kind === 'human.vote' ? workflowVoteActions : workflowHumanActions;
  const result: Record<string, boolean> = {};
  const actionLabels: Record<string, string> = {};
  const vote = kind === 'human.vote';
  let allowAbstain: boolean | undefined;
  if (labels !== undefined) {
    if (labels === null || typeof labels !== 'object' || Array.isArray(labels)) return invalid();
    for (const [key, label] of Object.entries(labels)) {
      if ((!known.includes(key) && !(vote && key === 'abstain')) || !isWorkflowActionLabel(label)) return invalid();
      actionLabels[key] = label;
    }
  }
  if (Array.isArray(value)) {
    if (value.length > known.length + (vote ? 1 : 0)) return invalid();
    for (const entry of value) {
      if (typeof entry !== 'object' || entry === null || Array.isArray(entry)
        || Object.keys(entry).some(key => !['key', 'name', 'enable'].includes(key))
        || typeof entry.key !== 'string' || typeof entry.enable !== 'boolean'
        || entry.name !== undefined && (typeof entry.name !== 'string' || entry.name.length > 128)) return invalid();
      const key = vote && entry.key === 'abstain' ? 'abstain'
        : vote && (entry.key === 'vote' || entry.key === 'pass') ? 'vote'
        : entry.key === 'pass' && (kind === 'human.task' || kind === 'human.claim') ? 'complete'
        : entry.key === 'release' && kind === 'human.claim' ? 'release' : sourceActions[entry.key];
      if (key === 'abstain') {
        if (allowAbstain !== undefined) return invalid();
        allowAbstain = entry.enable;
      } else {
        if (key === undefined || !known.includes(key) || key in result) return invalid();
        result[key] = entry.enable;
      }
      if (entry.name?.trim()) {
        const label = entry.name.trim();
        if (!isWorkflowActionLabel(label) || (key in actionLabels && actionLabels[key] !== label)) return invalid();
        actionLabels[key] = label;
      }
    }
  } else if (value !== undefined) {
    if (typeof value !== 'object' || value === null) return invalid();
    for (const [key, enabled] of Object.entries(value)) {
      if (!known.includes(key) || typeof enabled !== 'boolean') return invalid();
      result[key] = enabled;
    }
  }
  return { permissions: value === undefined ? undefined : result, actionLabels, allowAbstain };
}

export function readWorkflowOperationPermissions(value: unknown, kind = 'human.approval'): Record<string, boolean> {
  const { permissions } = readWorkflowActions(value, undefined, kind);
  if (!permissions) throw new Error('client.invalid_workflow_approval_policy');
  return permissions;
}
