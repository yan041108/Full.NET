import { describe, expect, it } from 'vitest';
import { readWorkflowActivityListeners } from './workflow-activity-listeners';
import { fromWorkflowVue3Tree, toWorkflowVue3Tree } from './workflow-vue3-adapter';

const listener = { listenerKey: 'done', eventKey: 'completed', actionKey: 'notify.initiator', actionVersion: 1 };
describe('受控活动监听器', () => {
  it.each(['created', 'assigned'])('审批与抄送往返保留 %s，拒绝客户端传入分配标识', eventKey => {
    const config = { ...listener, eventKey, enabled: false, actionKey: 'notify.initiator.wecom' };
    for (const node of [{ type: 1 }, { type: 2, recipientPolicy: { sources: [{ resolverKindKey: 'initiator' }] } }]) {
      const tree = { id: 'start', type: 0, childNode: { id: 'task', ...node, listeners: [config] } };
      expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree)).childNode).toMatchObject(tree.childNode);
      expect(() => readWorkflowActivityListeners([{ ...config, assignmentId: 'forged' }], node.type === 2)).toThrow();
    }
  });
  it.each(['created', 'assigned', 'completed', 'rejected'])('企业 Webhook 保留 %s 并限制订阅键', eventKey => {
    const webhook = { ...listener, eventKey, actionKey: 'webhook.activity' };
    const tree = { id: 'start', type: 0, childNode: { id: 'task', type: 1, listeners: [webhook] } };
    expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree)).childNode).toMatchObject(tree.childNode);
    expect(() => readWorkflowActivityListeners([{ ...webhook, url: 'https://example.org' }])).toThrow();
    expect(() => readWorkflowActivityListeners([{ ...webhook, listenerKey: 'Bad' }])).toThrow();
    if (eventKey === 'rejected') expect(() => readWorkflowActivityListeners([webhook], true)).toThrow();
    else expect(readWorkflowActivityListeners([webhook], true)).toEqual([webhook]);
  });
  it('节点内同步监听保留回填与跳转，拒绝未知执行阶段和客户端目标地址', () => {
    const connector = {
      fieldPolicies: { answer: 'editable' }, connectorPolicy: {
        connectorKey: 'check', connectorVersion: 1, inputFields: {}, inputConstants: { 'header.X-Workflow-Label': 'listener' },
        outputFields: { answer: 'data.answer' },
        codePath: 'code', acceptedCodes: [0], routeCodes: [{ code: 409, nextNodeKey: 'end' }]
      }
    };
    const item = { ...listener, eventKey: 'continued', actionKey: 'connector.sync', connector };
    for (const node of [{ type: 1 }, { type: 2, recipientPolicy: { sources: [{ resolverKindKey: 'initiator' }] } }]) {
      const tree = { id: 'start', type: 0, childNode: { ...node, id: 'step', listeners: [item], childNode: { type: 22, id: 'next' } } };
      expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree)).childNode).toMatchObject(tree.childNode);
    }
    expect(() => readWorkflowActivityListeners([{ ...item, eventKey: 'assigned' }])).toThrow();
    expect(() => readWorkflowActivityListeners([{ ...item, connector: { ...connector, url: 'https://example.org' } }])).toThrow();
    expect(() => readWorkflowActivityListeners([{ ...listener, connector }])).toThrow();
  });
  it('同步监听不能读取已隐藏的字段或写入父节点只读字段', () => {
    const item = { ...listener, eventKey: 'continued', actionKey: 'connector.sync', connector: {
      fieldPolicies: { title: 'readOnly', answer: 'editable' },
      connectorPolicy: { connectorKey: 'check', connectorVersion: 1, inputFields: { subject: 'title' }, outputFields: { answer: 'result' } }
    } };
    expect(readWorkflowActivityListeners([item], false, { title: 'readOnly', answer: 'required' })).toEqual([item]);
    for (const grants of [{ title: 'hidden' }, { answer: 'readOnly' }, { answer: 'hidden' }]) {
      expect(() => readWorkflowActivityListeners([item], false, grants)).toThrow('client.invalid_workflow_activity_listeners');
      expect(() => fromWorkflowVue3Tree({ id: 'start', type: 0,
        childNode: { id: 'step', type: 1, listeners: [item], fieldPolicies: grants } })).toThrow();
    }
  });
  it('规范化为独立副本，设计资产往返保留固定版本', () => {
    const parsed = readWorkflowActivityListeners([listener]);
    expect(parsed).toEqual([listener]); expect(parsed[0]).not.toBe(listener);
    const draft = { schemaVersion: 1, workflowKindKey: 'approval', nodes: [
      { nodeKey: 'start', nodeTypeKey: 'start', nodeSchemaVersion: 1, config: { nextNodeKeys: ['review'] } },
      { nodeKey: 'review', nodeTypeKey: 'human.approval', nodeSchemaVersion: 1, config: { nextNodeKeys: ['end'], listeners: parsed } },
      { nodeKey: 'end', nodeTypeKey: 'end', nodeSchemaVersion: 1, config: {} }
    ] };
    const roundtrip = fromWorkflowVue3Tree(toWorkflowVue3Tree(draft));
    expect(roundtrip.nodes.find(node => node.nodeKey === 'review')?.config).toMatchObject({ listeners: [listener] });
  });
  it('抄送固定名单与动态来源都保留完成监听器，拒绝驳回监听器', () => {
    for (const recipients of [{ recipientUserIds: ['01912345-6789-7abc-8def-0123456789ab'] },
      { recipientPolicy: { sources: [{ resolverKindKey: 'initiator' }] } }]) {
      const tree = { id: 'start', type: 0, childNode: { id: 'cc', type: 2, ...recipients, listeners: [listener] } };
      expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree)).childNode).toMatchObject(tree.childNode);
      expect(() => fromWorkflowVue3Tree({ ...tree, childNode: { ...tree.childNode,
        listeners: [{ ...listener, eventKey: 'rejected' }] } })).toThrow('client.invalid_workflow_activity_listeners');
    }
  });
  it('启停只接受布尔值，停用后仍然校验配置和键冲突', () => {
    const paused = { ...listener, enabled: false };
    const active = { ...listener, enabled: true };
    expect(readWorkflowActivityListeners([active])).toEqual([active]);
    expect(() => readWorkflowActivityListeners([paused, active])).toThrow();
    expect(() => readWorkflowActivityListeners([{ ...paused, actionKey: 'http' }])).toThrow();
  });
  it.each([null, {}, [{ ...listener, enabled: 'false' }], [{ ...listener, enabled: null }], [{ ...listener, script: 'run()' }], [{ ...listener, actionKey: 'http' }],
    [{ ...listener, actionVersion: '1' }], [{ ...listener, eventKey: 'started' }], [{ ...listener, eventKey: ['completed'] }], [listener, listener],
    [{ ...listener, listenerKey: 'bad key' }], Array.from({ length: 9 }, (_, index) => ({ ...listener, listenerKey: `key${index}` }))])(
    '拒绝未知或歧义配置 %j', value => expect(() => readWorkflowActivityListeners(value)).toThrow('client.invalid_workflow_activity_listeners'));
});

it('只允许已登记的节点通知渠道', () => {
  const email = { ...listener, actionKey: 'notify.initiator.email' };
  expect(readWorkflowActivityListeners([email])).toEqual([email]);
  expect(() => readWorkflowActivityListeners([{ ...email, actionKey: 'notify.initiator.any' }])).toThrow();
});
