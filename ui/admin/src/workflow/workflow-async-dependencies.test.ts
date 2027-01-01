import { describe, expect, it } from 'vitest';
import { workflowAsyncDependencyCandidates } from './workflow-async-dependencies';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';

function candidates(root: WorkflowVue3Node, consumer: string): (string | undefined)[] {
  return workflowAsyncDependencyCandidates(root, consumer).map(node => node.id);
}

describe('异步活动依赖候选', () => {
  it.each([10, 12, 13])('网关 %i 只为消费者提供所有到达路径必经的异步活动', type => {
    const root: WorkflowVue3Node = {
      id: 'start', type: 0, childNode: {
        id: 'prefix', type: 11, childNode: {
          id: 'gate', type, joinNodeKey: 'hidden-join',
          conditionNodes: [
            { id: 'left', type: 3, childNode: { id: 'branch-call', type: 11, childNode: { id: 'inside', type: 22 } } },
            { id: 'fallback', type: 3, childNode: { id: 'other', type: 22 } }
          ],
          childNode: { id: 'consumer', type: 22, childNode: { id: 'future', type: 11 } }
        }
      }
    };

    expect(candidates(root, 'inside')).toEqual(['prefix', 'branch-call']);
    expect(candidates(root, 'other')).toEqual(['prefix']);
    expect(candidates(root, 'consumer')).toEqual(['prefix']);
    expect(candidates(root, 'future')).toEqual(['prefix']);
    expect(candidates(root, 'prefix')).toEqual([]);
  });

  it.each([
    ['动态路由', 14, (nodeKey: string) => ({ routePolicy: { targets: [{ nodeKey }, { nodeKey: 'route' }] } })],
    ['子流程超时', 9, (nextNodeKey: string) => ({ childTimeoutPolicy: { actionKey: 'route', nextNodeKey } })]
  ] as const)('%s 可绕行时排除被跳过的活动', (_name, type, policy) => {
    const root = (target: string): WorkflowVue3Node => ({
      id: 'start', type: 0, childNode: {
        id: 'prefix', type: 11, childNode: {
          id: 'route', type, ...policy(target),
          childNode: { id: 'call', type: 11, childNode: { id: 'consumer', type: 22 } }
        }
      }
    });

    expect(candidates(root('call'), 'consumer')).toEqual(['prefix', 'call']);
    expect(candidates(root('consumer'), 'consumer')).toEqual(['prefix']);
  });
});
