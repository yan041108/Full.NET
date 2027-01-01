import type { WorkflowVue3Node } from './workflow-vue3-adapter';

export type EditableWorkflowNode = { -readonly [Key in keyof WorkflowVue3Node]: WorkflowVue3Node[Key] };

export function isDesignerRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** 只遍历真实活动，条件卡片只是网关分支的容器。 */
export function* designerActivities(node: WorkflowVue3Node | null | undefined): Generator<WorkflowVue3Node> {
  if (!node) return;
  yield node;
  for (const branch of node.conditionNodes ?? []) yield* designerActivities(branch.childNode);
  yield* designerActivities(node.childNode);
}

export function designerGatewayJoinKey(node: WorkflowVue3Node): string | undefined {
  const type = Number(node.type);
  return (type === 12 || type === 13) && node.id ? node.joinNodeKey ?? `${node.id}-join` : undefined;
}

export function* designerAssigneeSources(node: WorkflowVue3Node): Generator<Record<string, unknown>> {
  const groups = Array.isArray(node.groups) ? node.groups : [];
  const policies = [node.assigneePolicy, node.recipientPolicy, ...groups.filter(isDesignerRecord).map(group => group.assigneePolicy)];
  for (const policy of policies) {
    if (isDesignerRecord(policy) && Array.isArray(policy.sources)) yield* policy.sources.filter(isDesignerRecord);
  }
}

export function designerRouteTargets(node: WorkflowVue3Node): Record<string, unknown>[] {
  const policy = node.routePolicy;
  return isDesignerRecord(policy) && Array.isArray(policy.targets) ? policy.targets.filter(isDesignerRecord) : [];
}

/** 复制和删除需保留停用监听的引用，判断必经节点时只看生效的出口。 */
export function connectorRouteRows(node: WorkflowVue3Node, includeDisabled = false): Record<string, unknown>[] {
  const calls: unknown[] = [node];
  if (Array.isArray(node.listeners)) {
    for (const item of node.listeners) {
      if (isDesignerRecord(item) && item.actionKey === 'connector.sync' && (includeDisabled || item.enabled !== false)) calls.push(item.connector);
    }
  }
  return calls.flatMap(call => {
    if (!isDesignerRecord(call) || !isDesignerRecord(call.connectorPolicy)) return [];
    const { routeCodes, defaultCodeAction } = call.connectorPolicy;
    const rows = Array.isArray(routeCodes) ? routeCodes.filter(isDesignerRecord) : [];
    if (isDesignerRecord(defaultCodeAction) && defaultCodeAction.action === 'route') rows.push(defaultCodeAction);
    return rows;
  });
}

export function connectorRouteKeys(node: WorkflowVue3Node, includeDisabled = false): string[] {
  return connectorRouteRows(node, includeDisabled).flatMap(row => typeof row.nextNodeKey === 'string' ? [row.nextNodeKey] : []);
}

export function maySkipConnectorOutput(policy: Record<string, unknown>): boolean {
  return policy.ignoredCodes !== undefined || policy.routeCodes !== undefined ||
    (isDesignerRecord(policy.defaultCodeAction) && policy.defaultCodeAction.action !== 'terminate');
}

/** 仅显示普通后继之后的串行节点。网关、路由和业务命令不能被跨越。 */
export function connectorRouteTargets(child?: WorkflowVue3Node | null, endKey?: string) {
  const targets: { key: string; label: string }[] = [];
  const visited = new Set<string>();
  let current = child;
  while (current?.id && !visited.has(current.id)) {
    if ([12, 13].includes(Number(current.type))) return targets;
    if (current !== child) targets.push({ key: current.id, label: current.nodeName || current.id });
    if ([10, 14, 23].includes(Number(current.type))) return targets;
    visited.add(current.id);
    current = current.childNode;
  }
  if (!current && child && endKey) targets.push({ key: endKey, label: endKey });
  return targets;
}

/** 只依赖画布拓扑，未填完其他节点参数时也可选人或配置等待。 */
export function requiredDesignerPredecessors(root: WorkflowVue3Node, consumer: string, types: readonly number[]): WorkflowVue3Node[] {
  const start = root.id;
  if (!start || !consumer) return [];
  const end = root.endNodeKey ?? 'end';
  const edges = new Map<string, string[]>([[end, []]]);
  const producers: WorkflowVue3Node[] = [];

  function visit(node: WorkflowVue3Node, continuation: string): boolean {
    if (!node.id || edges.has(node.id)) return false;
    const next = node.childNode?.id ?? continuation;
    const outgoing: string[] = [];
    edges.set(node.id, outgoing);
    outgoing.push(...connectorRouteKeys(node));
    const type = Number(node.type);
    if (types.includes(type)) producers.push(node);

    const branches = [10, 12, 13].includes(type) ? node.conditionNodes : undefined;
    if (branches?.length) {
      const join = designerGatewayJoinKey(node);
      if (join) {
        if (edges.has(join)) return false;
        edges.set(join, [next]);
      }
      const boundary = join ?? next;
      for (const branch of branches) {
        outgoing.push(branch.childNode?.id ?? boundary);
        if (branch.childNode && !visit(branch.childNode, boundary)) return false;
      }
    } else {
      outgoing.push(next);
    }

    if (type === 14) {
      for (const target of designerRouteTargets(node)) {
        if (typeof target.nodeKey === 'string') outgoing.push(target.nodeKey);
      }
    }
    const timeout = node.childTimeoutPolicy;
    if (type === 9 && isDesignerRecord(timeout) && timeout.actionKey === 'route' && typeof timeout.nextNodeKey === 'string') {
      outgoing.push(timeout.nextNodeKey);
    }
    return !node.childNode || visit(node.childNode, continuation);
  }

  if (!visit(root, end) || !reachesConsumer()) return [];
  return producers.filter(producer => producer.id !== consumer && !reachesConsumer(producer.id));

  function reachesConsumer(excluded?: string): boolean {
    const pending = [start];
    const visited = new Set<string>();
    while (pending.length) {
      const key = pending.pop()!;
      if (key === excluded || visited.has(key)) continue;
      if (key === consumer) return true;
      visited.add(key);
      for (const successor of edges.get(key) ?? []) pending.push(successor);
    }
    return false;
  }
}
