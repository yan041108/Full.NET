import { describe, expect, it } from 'vitest';
import { groupWorkflowConditions, readWorkflowCondition, projectWorkflowCondition } from './workflow-conditions';
import { fromWorkflowVue3Tree, toWorkflowVue3Tree } from './workflow-vue3-adapter';

const leaf = { fieldKey: 'amount', operator: 'in', value: [1, 2] };
describe('有界工作流组合条件', () => {
  it('按本层编号应用括号和 AND 优先级，保留集合叶子类型', () => {
    const second = { fieldKey: 'name', operator: 'isEmpty' };
    const third = { fieldKey: 'urgent', operator: 'equals', value: false };
    const items = [leaf, second, third];
    expect(groupWorkflowConditions('1 OR 2 and 3', items)).toEqual({ operator: 'or', conditions: [leaf, { operator: 'and', conditions: [second, third] }] });
    expect(groupWorkflowConditions('1 and (2 or 3)', items)).toEqual({ operator: 'and', conditions: [leaf, { operator: 'or', conditions: [second, third] }] });
    expect(projectWorkflowCondition(leaf)).toEqual({ condition: leaf });
    expect(() => groupWorkflowConditions('1 and (2 or 3)', items, 6)).toThrow();
    for (const input of ['1 or 2', '1 or 2 or 2', '1 and (2 or 3', '0 or 1 or 2', '1 or 2 or 4', '1 or 2 or 3)', '1 || 2 && 3', '1 and eval(2) or 3'])
      expect(() => groupWorkflowConditions(input, items)).toThrow();
  });
  it('复制组合树并保留类型和集合', () => {
    const condition = { operator: 'and', conditions: [leaf, { operator: 'or', conditions: [leaf, leaf] }] };
    expect(readWorkflowCondition(condition)).toEqual(condition);
    expect(readWorkflowCondition(condition)).not.toBe(condition);
  });
  it.each([
    { operator: 'and', conditions: [] },
    { ...leaf, value: [1, 1] },
    { ...leaf, value: Array.from({ length: 33 }, (_, index) => index) },
    { ...leaf, listeners: [] },
    { operator: 'or', conditions: [leaf] }
  ])('拒绝无界或扩展条件 %j', condition => {
    expect(() => readWorkflowCondition(condition)).toThrow('client.invalid_workflow_gateway');
  });
  it('发起人条件保留否定语义并限制整份定义的目录来源', () => {
    const scope = { sources: Array.from({ length: 8 }, () => ({ resolverKindKey: 'initiator_primary_unit_leader' })) };
    const member = { operator: 'notIn', initiatorScope: scope };
    const tree = (condition: unknown) => ({ id: 'start', type: 0, workflowKindKey: 'automation', childNode: {
      id: 'gateway', type: 10, conditionNodes: [
        { id: 'yes', branchKey: 'yes', type: 3, condition, childNode: { id: 'emptyYes', type: 22 } },
        { id: 'no', branchKey: 'no', type: 3, isDefault: true, childNode: { id: 'emptyNo', type: 22 } }
      ]
    } });
    const draft = fromWorkflowVue3Tree(tree(member));
    const reopened = toWorkflowVue3Tree(draft);
    expect(reopened.childNode?.conditionNodes?.[0]?.childNode?.nodeName).toBe('空节点');
    expect(fromWorkflowVue3Tree(reopened)).toMatchObject(draft);
    expect(reopened.childNode?.conditionNodes?.[0]?.condition).toEqual(member);
    expect(() => fromWorkflowVue3Tree(tree({ operator: 'or', conditions: [member, member] }))).not.toThrow();
    expect(() => fromWorkflowVue3Tree(tree({ operator: 'or', conditions: [member, member, member] }))).toThrow('client.invalid_workflow_gateway');
  });
  it('组合条件与空节点经过树和 Draft 往返保留', () => {
    const condition = { operator: 'and', conditions: [leaf, { fieldKey: 'urgent', operator: 'isNotEmpty' }] };
    const draft = fromWorkflowVue3Tree({ id: 'start', type: 0, nodeName: '发起人', workflowKindKey: 'automation', childNode: {
      id: 'gateway', type: 10, nodeName: '条件分支', conditionNodes: [
        { id: 'yes', branchKey: 'yes', type: 3, condition, childNode: { id: 'emptyYes', type: 22, nodeName: '空节点' } },
        { id: 'no', branchKey: 'no', type: 3, isDefault: true, childNode: { id: 'emptyNo', type: 22, nodeName: '空节点' } }
      ]
    } });
    const roundTrip = fromWorkflowVue3Tree(toWorkflowVue3Tree(draft));
    expect(roundTrip).toEqual(draft);
    expect(draft.nodes.filter(node => node.nodeTypeKey === 'control.empty')).toHaveLength(2);
  });
});
