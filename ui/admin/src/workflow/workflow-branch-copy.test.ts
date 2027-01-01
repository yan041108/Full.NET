import { describe, expect, it } from 'vitest';
import { copyWorkflowBranch } from './workflow-branch-copy';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';

const participant = (nodeKey: string) => ({ resolverKindKey: 'previous_node_participants', nodeKey });
const previous = (nodeKey: string) => ({ resolverKindKey: 'previous_node_actors', nodeKey });

function model() {
  const original = {
    id: 'source', type: 3, branchKey: 'trusted', nodeName: '已配置分支',
    childNode: {
      id: 'local-call', type: 11, childNode: {
        id: 'first-review', type: 1, awaitActivityNodeKeys: ['local-call', 'shared-call'],
        assigneePolicy: { sources: [{ resolverKindKey: 'starter_selected_users',
          selectionPolicy: { selectionKey: 'starter-review', modeKey: 'single', maximumUsers: 1 } }] },
        childNode: {
          id: 'route', type: 14, routePolicy: { modeKey: 'decision_field', decisionFieldKey: 'decision', targets: [
            { targetKey: 'fast', nodeKey: 'second-review', regionKey: 'fast-region', maximumIterations: 2 },
            { targetKey: 'shared', nodeKey: 'shared-exit', regionKey: 'shared-region', maximumIterations: 1 }
          ] },
          childNode: {
            id: 'inner', type: '12' as unknown as number, joinNodeKey: 'imported-join', joinNodeName: '已命名汇合',
            conditionNodes: [
              { id: 'inner-a', type: 3, branchKey: 'inner-a', childNode: {
                id: 'second-review', type: 21, returnTargetNodeKey: 'first-review', groups: [{ groupKey: 'reviewers', assigneePolicy: { sources: [previous('first-review'), participant('first-review')] } }]
              } },
              { id: 'inner-b', type: 3, branchKey: 'inner-b', childNode: {
                id: 'trace-cc', type: 2, recipientPolicy: { sources: [previous('shared-review')] }
              } }
            ],
            childNode: { id: 'subprocess', type: 9, childTimeoutPolicy: { actionKey: 'route', nextNodeKey: 'local-end' },
              childNode: { id: 'local-end', type: 22 } }
          }
        }
      }
    }
  };
  const gateway = { id: 'gateway', type: 10,
    conditionNodes: [original as WorkflowVue3Node, { id: 'fallback', type: 3, isDefault: true }],
    childNode: { id: 'shared-exit', type: 22 } };
  const root = { id: 'start', type: 0, endNodeKey: 'end', childNode: gateway,
    boundaryAwaitActivityNodeKeys: { 'imported-join': ['local-call', 'shared-call'], end: ['shared-call'] } };
  return { root, gateway, original };
}

describe('复制设计器分支', () => {
  it('同步调用和停用监听的跳转目标跟随分支副本', () => {
    const connectorPolicy = { routeCodes: [{ code: 409, nextNodeKey: 'target' }], defaultCodeAction: { action: 'route', nextNodeKey: 'finish' } };
    const branches: WorkflowVue3Node[] = [{ id: 'a', type: 3, childNode: { id: 'review', type: 1,
      listeners: [{ actionKey: 'connector.sync', enabled: false, connector: { connectorPolicy } }],
      childNode: { id: 'sync', type: 6, connectorPolicy, childNode: { id: 'step', type: 22,
        childNode: { id: 'target', type: 22, childNode: { id: 'finish', type: 22 } } } } } }, { id: 'b', type: 3, isDefault: true }];
    const root = { id: 'start', type: 0, childNode: { id: 'gate', type: 10, conditionNodes: branches } };
    expect(copyWorkflowBranch(root, 'gate', 0)).toBe(true);
    const copy = branches[1]!.childNode!;
    const target = copy.childNode!.childNode!.childNode!;
    const policy = { routeCodes: [{ code: 409, nextNodeKey: target.id }], defaultCodeAction: { action: 'route', nextNodeKey: target.childNode!.id } };
    expect(copy.childNode!.connectorPolicy).toEqual(policy);
    expect(copy.listeners).toMatchObject([{ connector: { connectorPolicy: policy } }]);
    expect(connectorPolicy.routeCodes[0]!.nextNodeKey).toBe('target');
  });
  it('重绑副本中的等待、路由及人员引用，保留原分支、外部引用和默认出口', () => {
    const { root, gateway, original } = model();
    const baseline = JSON.stringify(original.childNode);
    expect(copyWorkflowBranch(root, gateway.id, 0)).toBe(true);
    const cloned = gateway.conditionNodes[1]!;
    const call = cloned.childNode!;
    const first = call.childNode!;
    const route = first.childNode!;
    const inner = route.childNode!;
    const second = inner.conditionNodes![0]!.childNode!;
    const cc = inner.conditionNodes![1]!.childNode!;
    const child = inner.childNode!;

    expect(cloned.id).not.toBe(original.id);
    expect(cloned).toMatchObject({ nodeName: '已配置分支', branchKey: cloned.id, priorityLevel: 2 });
    expect(gateway.conditionNodes[2]).toMatchObject({ id: 'fallback', isDefault: true, priorityLevel: 3 });
    expect(first.awaitActivityNodeKeys).toEqual([call.id, 'shared-call']);
    expect(first.assigneePolicy).toMatchObject({ sources: [{ selectionPolicy: {
      selectionKey: expect.not.stringMatching(/^starter-review$/), modeKey: 'single', maximumUsers: 1
    } }] });
    expect(route.routePolicy).toMatchObject({ decisionFieldKey: 'decision', targets: [
      { targetKey: 'fast', nodeKey: second.id, regionKey: expect.not.stringMatching(/^fast-region$/), maximumIterations: 2 },
      { targetKey: 'shared', nodeKey: 'shared-exit', regionKey: expect.not.stringMatching(/^shared-region$/) }
    ] });
    expect(second.returnTargetNodeKey).toBe(first.id);
    expect(second.groups).toEqual([{ groupKey: 'reviewers', assigneePolicy: { sources: [previous(first.id!), participant(first.id!)] } }]);
    expect(cc.recipientPolicy).toEqual({ sources: [previous('shared-review')] });
    expect(child.childTimeoutPolicy).toEqual({ actionKey: 'route', nextNodeKey: child.childNode!.id });
    expect(inner.joinNodeKey).not.toBe('imported-join');
    expect(inner.joinNodeName).toBe('已命名汇合');
    expect(root.boundaryAwaitActivityNodeKeys).toEqual({
      'imported-join': ['local-call', 'shared-call'],
      end: ['shared-call'],
      [inner.joinNodeKey!]: [call.id, 'shared-call']
    });
    expect(JSON.stringify(original.childNode)).toBe(baseline);

    expect(copyWorkflowBranch(root, gateway.id, 0)).toBe(true);
    const next = gateway.conditionNodes[1]!;
    expect(next.id).not.toBe(cloned.id);
    expect(next.childNode!.childNode!.assigneePolicy).not.toEqual(first.assigneePolicy);
    expect(next.childNode!.childNode!.childNode!.routePolicy).not.toEqual(route.routePolicy);
  });

  it('无效操作不改变现有分支', () => {
    const { root, gateway } = model();
    const original = JSON.stringify(root);
    expect(copyWorkflowBranch(root, gateway.id, 1)).toBe(false);
    expect(copyWorkflowBranch(root, gateway.id, 9)).toBe(false);
    expect(JSON.stringify(root)).toBe(original);
  });
});
