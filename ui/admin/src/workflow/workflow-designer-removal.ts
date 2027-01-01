import { isPreviousActivitySource } from './workflow-assignee-references';
import {
  connectorRouteKeys,
  designerActivities,
  designerAssigneeSources,
  designerGatewayJoinKey,
  designerRouteTargets,
  isDesignerRecord,
  type EditableWorkflowNode
} from './workflow-designer-graph';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';

export type WorkflowRemovalTarget =
  | { kind: 'node'; nodeId: string }
  | { kind: 'branch'; gatewayId: string; index: number };
export interface WorkflowRemovalBlocker {
  source: string;
  target: string;
  kind: 'await' | 'route' | 'assignee' | 'timeout' | 'returnTarget' | 'withdrawal' | 'joinAwait';
}
type WorkflowRemovalResult =
  | { kind: 'removed' | 'unavailable' }
  | { kind: 'blocked'; blockers: WorkflowRemovalBlocker[] };

interface RemovalPlan {
  removed: WorkflowVue3Node[];
  collapsedJoin?: string;
  apply(): void;
}

/** 先核对删除后仍存在的引用；阻止时不修改画布。 */
export function removeWorkflowSelection(root: EditableWorkflowNode, target: WorkflowRemovalTarget): WorkflowRemovalResult {
  const nodes = [...designerActivities(root)];
  const plan = target.kind === 'node' ? planNodeRemoval(nodes, target.nodeId) : planBranchRemoval(nodes, target);
  if (!plan) return { kind: 'unavailable' };

  const names = new Map<string, string>();
  for (const node of nodes) {
    if (node.id) names.set(node.id, describe(node.nodeName, node.id));
    const join = designerGatewayJoinKey(node);
    if (join) names.set(join, describe(node.joinNodeName, join));
  }
  const removed = new Set(plan.removed);
  const removedKeys = new Set(plan.removed.flatMap(node =>
    [node.id, designerGatewayJoinKey(node)].filter((key): key is string => key !== undefined)));
  const blockers = new Map<string, WorkflowRemovalBlocker>();
  function check(source: string, kind: WorkflowRemovalBlocker['kind'], targetKey: unknown): void {
    if (typeof targetKey !== 'string' || !removedKeys.has(targetKey)) return;
    const blocker = { source, target: names.get(targetKey) ?? targetKey, kind };
    blockers.set(JSON.stringify(blocker), blocker);
  }

  for (const node of nodes) {
    if (removed.has(node)) continue;
    const source = describe(node.nodeName, node.id);
    if (Array.isArray(node.awaitActivityNodeKeys)) {
      for (const key of node.awaitActivityNodeKeys) check(source, 'await', key);
    }
    for (const key of new Set(connectorRouteKeys(node, true))) check(source, 'route', key);
    for (const route of designerRouteTargets(node)) check(source, 'route', route.nodeKey);
    for (const policy of designerAssigneeSources(node)) {
      if (isPreviousActivitySource(policy.resolverKindKey)) check(source, 'assignee', policy.nodeKey);
    }
    check(source, 'returnTarget', node.returnTargetNodeKey);
    if (isDesignerRecord(node.childTimeoutPolicy) && node.childTimeoutPolicy.actionKey === 'route') {
      check(source, 'timeout', node.childTimeoutPolicy.nextNodeKey);
    }
  }

  const withdrawal = root.withdrawalPolicy;
  if (isDesignerRecord(withdrawal) && withdrawal.modeKey === 'at_active_nodes' && Array.isArray(withdrawal.nodeKeys)) {
    for (const key of withdrawal.nodeKeys) check(describe(root.nodeName, root.id), 'withdrawal', key);
  }

  const boundaries = root.boundaryAwaitActivityNodeKeys;
  if (isDesignerRecord(boundaries)) {
    for (const [boundary, dependencies] of Object.entries(boundaries)) {
      if (!Array.isArray(dependencies)) continue;
      const source = names.get(boundary) ?? boundary;
      if (boundary === plan.collapsedJoin && dependencies.length > 0) {
        blockers.set(`join:${boundary}`, { source, target: source, kind: 'joinAwait' });
      }
      if (!removedKeys.has(boundary)) {
        for (const key of dependencies) check(source, 'await', key);
      }
    }
  }

  if (blockers.size > 0) return { kind: 'blocked', blockers: [...blockers.values()] };
  plan.apply();
  if (isDesignerRecord(boundaries)) {
    for (const key of removedKeys) delete boundaries[key];
    if (Object.keys(boundaries).length === 0) delete root.boundaryAwaitActivityNodeKeys;
  }
  return { kind: 'removed' };
}

function describe(name: string | undefined, key: string | undefined): string {
  return name && key && name !== key ? `${name} (${key})` : name || key || '';
}

function findContainer(nodes: WorkflowVue3Node[], target: WorkflowVue3Node): WorkflowVue3Node | undefined {
  for (const node of nodes) {
    if (node.childNode === target) return node;
    const branch = node.conditionNodes?.find(item => item.childNode === target);
    if (branch) return branch;
  }
  return undefined;
}

function planNodeRemoval(nodes: WorkflowVue3Node[], id: string): RemovalPlan | undefined {
  const node = nodes.find(item => item.id === id);
  if (!node || node.conditionNodes?.length) return undefined;
  const container = findContainer(nodes, node);
  if (!container) return undefined;
  return { removed: [node], apply: () => { container.childNode = node.childNode; } };
}

function planBranchRemoval(
  nodes: WorkflowVue3Node[], target: Extract<WorkflowRemovalTarget, { kind: 'branch' }>
): RemovalPlan | undefined {
  const gateway = nodes.find(node => node.id === target.gatewayId);
  const branches = gateway?.conditionNodes;
  const branch = branches?.[target.index];
  if (!gateway || !branches || !branch || branch.isDefault === true || branches.length < 2) return undefined;

  const removed = [...designerActivities(branch.childNode)];
  if (branches.length > 2) {
    return {
      removed,
      apply: () => {
        branches.splice(target.index, 1);
        branches.forEach((item, index) => { (item as EditableWorkflowNode).priorityLevel = index + 1; });
      }
    };
  }

  const container = findContainer(nodes, gateway);
  if (!container) return undefined;
  const remaining = branches.find(item => item !== branch)!;
  return {
    removed: [...removed, gateway],
    collapsedJoin: designerGatewayJoinKey(gateway),
    apply: () => {
      const head = remaining.childNode;
      if (!head) {
        container.childNode = gateway.childNode;
        return;
      }
      let tail = head;
      while (tail.childNode) tail = tail.childNode;
      tail.childNode = gateway.childNode;
      container.childNode = head;
    }
  };
}
