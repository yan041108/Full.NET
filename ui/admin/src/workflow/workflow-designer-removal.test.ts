import { describe, expect, it } from 'vitest';
import type { EditableWorkflowNode } from './workflow-designer-graph';
import { removeWorkflowSelection } from './workflow-designer-removal';

describe('设计器删除前校验引用', () => {
  it('已停用的监听仍需解除跳转和默认目标引用才能删除节点', () => {
    const connectorPolicy = { routeCodes: [{ code: 400, nextNodeKey: 'target' }], defaultCodeAction: { action: 'route', nextNodeKey: 'endStep' } };
    const root = { id: 'start', type: 0, childNode: { id: 'review', type: 1,
      listeners: [{ actionKey: 'connector.sync', enabled: false, connector: { connectorPolicy } }],
      childNode: { id: 'first', type: 22, childNode: { id: 'target', type: 22, childNode: { id: 'endStep', type: 22 } } } } };
    for (const nodeId of ['target', 'endStep']) {
      expect(removeWorkflowSelection(root, { kind: 'node', nodeId })).toEqual({
        kind: 'blocked', blockers: [{ source: 'review', target: nodeId, kind: 'route' }] });
    }
  });
  it('前序参与人引用未解除时阻止删除来源活动', () => {
    const root = { id: 'start', type: 0, childNode: { id: 'first', type: 18, childNode: {
      id: 'copy', type: 2, recipientPolicy: { sources: [{ resolverKindKey: 'previous_node_participants', nodeKey: 'first' }] }
    } } };
    expect(removeWorkflowSelection(root, { kind: 'node', nodeId: 'first' })).toEqual({
      kind: 'blocked', blockers: [{ source: 'copy', target: 'first', kind: 'assignee' }] });
  });
  it('固定退回节点在解除引用前不能删除', () => {
    const root = { id: 'start', type: 0, childNode: { id: 'first', type: 1, childNode: { id: 'second', type: 18, returnTargetNodeKey: 'first' } } };
    expect(removeWorkflowSelection(root, { kind: 'node', nodeId: 'first' })).toEqual({
      kind: 'blocked', blockers: [{ source: 'second', target: 'first', kind: 'returnTarget' }] });
  });
  it('阻止删除被路由、等待、超时、前序办理人或撤回引用的节点', () => {
    const root: EditableWorkflowNode = {
      id: 'start', type: 0, withdrawalPolicy: { modeKey: 'at_active_nodes', nodeKeys: ['review'] },
      boundaryAwaitActivityNodeKeys: { end: ['producer'] },
      childNode: {
        id: 'route', type: 14, routePolicy: { targets: [{ nodeKey: 'producer' }] },
        childNode: {
          id: 'detour', type: 22, childNode: {
            id: 'producer', type: 11, childNode: {
              id: 'subprocess', type: 9, childTimeoutPolicy: { actionKey: 'route', nextNodeKey: 'review' },
              childNode: {
                id: 'review', type: 1, awaitActivityNodeKeys: ['producer'],
                childNode: {
                  id: 'notify', type: 2, recipientPolicy: { sources: [{ resolverKindKey: 'previous_node_actors', nodeKey: 'review' }] }
                }
              }
            }
          }
        }
      }
    };
    const original = JSON.stringify(root);
    expect(removeWorkflowSelection(root, { kind: 'node', nodeId: 'producer' })).toEqual({
      kind: 'blocked', blockers: [
        { source: 'route', target: 'producer', kind: 'route' },
        { source: 'review', target: 'producer', kind: 'await' },
        { source: 'end', target: 'producer', kind: 'await' }
      ]
    });
    expect(removeWorkflowSelection(root, { kind: 'node', nodeId: 'review' })).toEqual({
      kind: 'blocked', blockers: [
        { source: 'subprocess', target: 'review', kind: 'timeout' },
        { source: 'notify', target: 'review', kind: 'assignee' },
        { source: 'start', target: 'review', kind: 'withdrawal' }
      ]
    });
    expect(removeWorkflowSelection(root, { kind: 'node', nodeId: 'start' })).toEqual({ kind: 'unavailable' });
    expect(JSON.stringify(root)).toBe(original);
    expect(removeWorkflowSelection(root, { kind: 'node', nodeId: 'detour' })).toEqual({ kind: 'removed' });
    expect(root.childNode?.childNode?.id).toBe('producer');
  });

  it('删除分支前检查整个子图；删除后只清除该子图的汇合点元数据', () => {
    const root: EditableWorkflowNode = {
      id: 'start', type: 0, withdrawalPolicy: { modeKey: 'at_active_nodes', nodeKeys: ['local-review'] },
      boundaryAwaitActivityNodeKeys: { 'inner-join': ['local-call'], end: ['shared-call'] },
      childNode: {
        id: 'outer', type: 12, conditionNodes: [
          { id: 'drop', type: 3, childNode: { id: 'local-call', type: 11, childNode: {
            id: 'inner', type: 12, joinNodeKey: 'inner-join', conditionNodes: [
              { id: 'inner-left', type: 3, childNode: { id: 'local-review', type: 1 } },
              { id: 'inner-right', type: 3, childNode: { id: 'other', type: 22 } }
            ]
          } } },
          { id: 'retain-a', type: 3, childNode: { id: 'task-a', type: 22 } },
          { id: 'retain-b', type: 3, childNode: { id: 'task-b', type: 22 } }
        ],
        childNode: { id: 'after', type: 22 }
      }
    };
    const target = { kind: 'branch', gatewayId: 'outer', index: 0 } as const;
    expect(removeWorkflowSelection(root, target)).toEqual({
      kind: 'blocked', blockers: [{ source: 'start', target: 'local-review', kind: 'withdrawal' }]
    });
    expect(root.childNode?.conditionNodes).toHaveLength(3);
    delete root.withdrawalPolicy;
    expect(removeWorkflowSelection(root, target)).toEqual({ kind: 'removed' });
    expect(root.childNode?.conditionNodes?.map(branch => [branch.id, branch.priorityLevel]))
      .toEqual([['retain-a', 1], ['retain-b', 2]]);
    expect(root.childNode?.childNode?.id).toBe('after');
    expect(root.boundaryAwaitActivityNodeKeys).toEqual({ end: ['shared-call'] });
  });

  it('折叠两路网关前保护汇合等待，并把保留分支接回公共后继', () => {
    const root: EditableWorkflowNode = { id: 'start', type: 0, boundaryAwaitActivityNodeKeys: { join: ['call'] },
      childNode: { id: 'gate', type: 12, joinNodeKey: 'join',
        conditionNodes: [
          { id: 'drop', type: 3, childNode: { id: 'drop-task', type: 22 } },
          { id: 'keep', type: 3, childNode: { id: 'head', type: 22, childNode: { id: 'tail', type: 22 } } }
        ],
        childNode: { id: 'shared-next', type: 22 }
      }
    };
    const target = { kind: 'branch', gatewayId: 'gate', index: 0 } as const;
    const original = JSON.stringify(root);
    expect(removeWorkflowSelection(root, target)).toEqual({
      kind: 'blocked', blockers: [{ kind: 'joinAwait', source: 'join', target: 'join' }]
    });
    expect(JSON.stringify(root)).toBe(original);
    delete root.boundaryAwaitActivityNodeKeys;
    expect(removeWorkflowSelection(root, target)).toEqual({ kind: 'removed' });
    expect(root.childNode).toMatchObject({ id: 'head', childNode: { id: 'tail', childNode: { id: 'shared-next' } } });
  });

  it('拒绝直接删除默认分支', () => {
    const gateway = { id: 'gate', type: 10, conditionNodes: [
      { id: 'chosen', type: 3, childNode: { id: 'first', type: 22 } },
      { id: 'fallback', type: 3, isDefault: true, childNode: { id: 'second', type: 22 } }
    ] };
    const root = { id: 'start', type: 0, childNode: gateway };
    expect(removeWorkflowSelection(root, { kind: 'branch', gatewayId: 'gate', index: 1 })).toEqual({ kind: 'unavailable' });
    expect(gateway.conditionNodes).toHaveLength(2);
  });
});
