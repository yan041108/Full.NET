import { isPreviousActivitySource } from './workflow-assignee-references';
import { maximumDesignerGatewayBranches } from './workflow-gateway-limits';
import {
  connectorRouteRows,
  designerActivities as activities,
  designerAssigneeSources as assigneeSources,
  designerGatewayJoinKey as gatewayJoinKey,
  designerRouteTargets as routeTargets,
  isDesignerRecord as isRecord,
  type EditableWorkflowNode as EditableNode
} from './workflow-designer-graph';

let fallbackCopySequence = 0;

/** 在独立的草稿副本内复制分支，重新绑定仅属于原分支内部的节点引用。 */
export function copyWorkflowBranch(root: EditableNode, gatewayId: string, index: number): boolean {
  const nodes = [...activities(root)];
  const gateway = nodes.find(node => node.id === gatewayId);
  const branches = gateway?.conditionNodes;
  if (!branches || branches.length >= maximumDesignerGatewayBranches(Number(gateway?.type))) return false;
  const source = branches[index];
  if (!source || source.isDefault === true) return false;

  const used = new Set<string>();
  const reserve = (key: unknown) => { if (typeof key === 'string') used.add(key); };
  reserve(root.endNodeKey ?? 'end');
  for (const node of nodes) {
    reserve(node.id);
    reserve(gatewayJoinKey(node));
    for (const branch of node.conditionNodes ?? []) {
      reserve(branch.id);
      reserve(branch.branchKey);
    }
    for (const target of routeTargets(node)) reserve(target.regionKey);
    for (const sourcePolicy of assigneeSources(node)) {
      if (isRecord(sourcePolicy.selectionPolicy)) reserve(sourcePolicy.selectionPolicy.selectionKey);
    }
  }

  const copyKey = globalThis.crypto?.randomUUID?.() ?? `${Date.now().toString(36)}-${++fallbackCopySequence}`;
  let sequence = 0;
  function allocate(prefix: string): string {
    let key: string;
    do {
      key = `${prefix}-${copyKey}-${++sequence}`;
    } while (used.has(key));
    used.add(key);
    return key;
  }

  const clone = JSON.parse(JSON.stringify(source)) as EditableNode;
  const copiedNodes = [...activities(clone.childNode)] as EditableNode[];
  const nodeKeys = new Map<string, string>();
  const joinKeys = new Map<string, string>();

  function renewBranch(branch: EditableNode): void {
    branch.id = allocate('branch');
    if (branch.isDefault !== true) branch.branchKey = branch.id;
  }

  renewBranch(clone);
  // 先为整棵副本分配标识，再改写引用，前跳与回边都能找到同一份映射。
  for (const node of copiedNodes) {
    const oldId = node.id;
    const oldJoin = gatewayJoinKey(node);
    node.id = allocate('node');
    if (oldId) nodeKeys.set(oldId, node.id);
    if (oldJoin) {
      node.joinNodeKey = allocate('join');
      joinKeys.set(oldJoin, node.joinNodeKey);
      nodeKeys.set(oldJoin, node.joinNodeKey);
    }
    for (const branch of node.conditionNodes ?? []) renewBranch(branch);
  }

  const remap = (key: unknown) => typeof key === 'string' ? nodeKeys.get(key) ?? key : key;
  for (const node of copiedNodes) {
    if (node.returnTargetNodeKey !== undefined) node.returnTargetNodeKey = remap(node.returnTargetNodeKey);
    if (Array.isArray(node.awaitActivityNodeKeys)) node.awaitActivityNodeKeys = node.awaitActivityNodeKeys.map(remap);
    for (const policy of assigneeSources(node)) {
      if (isPreviousActivitySource(policy.resolverKindKey)) policy.nodeKey = remap(policy.nodeKey);
      if (policy.resolverKindKey === 'starter_selected_users' && isRecord(policy.selectionPolicy)) {
        policy.selectionPolicy.selectionKey = allocate('selection');
      }
    }
    for (const row of connectorRouteRows(node, true)) row.nextNodeKey = remap(row.nextNodeKey);
    for (const target of routeTargets(node)) {
      target.nodeKey = remap(target.nodeKey);
      target.regionKey = allocate('region');
    }
    if (isRecord(node.childTimeoutPolicy) && node.childTimeoutPolicy.actionKey === 'route') {
      node.childTimeoutPolicy.nextNodeKey = remap(node.childTimeoutPolicy.nextNodeKey);
    }
  }

  // 汇合点在树上不可见，依赖保存在根节点。共享边界仍沿用原配置。
  const boundaries = root.boundaryAwaitActivityNodeKeys;
  if (isRecord(boundaries)) {
    for (const [original, copied] of joinKeys) {
      const dependency = boundaries[original];
      if (Array.isArray(dependency)) boundaries[copied] = dependency.map(remap);
    }
  }
  branches.splice(index + 1, 0, clone);
  branches.forEach((branch, position) => { (branch as EditableNode).priorityLevel = position + 1; });
  return true;
}
