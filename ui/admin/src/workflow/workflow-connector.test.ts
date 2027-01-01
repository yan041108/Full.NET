import { describe, expect, it } from 'vitest';
import { configureNextConnector, readWorkflowConnector } from './workflow-connector';
import { fromWorkflowVue3Tree, toWorkflowVue3Tree } from './workflow-vue3-adapter';
const config = { fieldPolicies: { title: 'readOnly', count: 'editable' }, connectorPolicy: { connectorKey: 'credit.check', connectorVersion: 1, inputFields: { subject: 'title' }, outputFields: { count: 'score' } } };
describe('受控连接器配置', () => {
  it('保留固定版本和闭合映射，无损往返嵌套树', () => {
    const tree = { id: 'start', type: 0, childNode: { id: 'call', type: 6, ...config, childNode: null } };
    const draft = fromWorkflowVue3Tree(tree); expect(draft.nodes.find(node => node.nodeKey === 'call')).toMatchObject({ nodeTypeKey: 'integration.trigger', config });
    expect(toWorkflowVue3Tree(draft)).toMatchObject(tree); expect(readWorkflowConnector(config)).toEqual(config);
  });
  it('插入后续调用保留下游，再编辑时保留节点键和等待依赖并清除旧绑定', () => {
    const child = { id: 'next', type: 22 };
    const mixed = { ...config, connectorPolicy: { ...config.connectorPolicy, inputConstants: { priority: 0, audit: false, tax: '1.20' } } };
    const next = configureNextConnector(child, mixed, '后续调用');
    const edited = configureNextConnector({ ...next, boundConnectorHash: 'a'.repeat(64), awaitActivityNodeKeys: ['wait'] }, mixed, 'other');
    expect(edited).toMatchObject({ ...mixed, id: next.id, type: 6, childNode: child, nodeName: '后续调用', awaitActivityNodeKeys: ['wait'] });
    expect(edited).not.toHaveProperty('boundConnectorHash');
    const tree = { id: 'start', type: 0, childNode: next };
    expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree)).childNode).toMatchObject(next);
  });
  it.each([null, [], { subject: 'conflict' }, { val: null }, { val: {} }, { val: 0.5 }, { val: Number.MAX_SAFE_INTEGER + 1 },
    { val: 'x'.repeat(1025) }, Object.fromEntries(Array.from({ length: 16 }, (_, n) => ['v' + n, n]))])(
    '拒绝冲突或越界的固定值 %j', inputConstants => {
      expect(() => readWorkflowConnector({ ...config, connectorPolicy: { ...config.connectorPolicy, inputConstants } })).toThrow();
    });
  it.each([
    { ...config, connectorPolicy: { ...config.connectorPolicy, url: 'https://example.org' } },
    { ...config, connectorPolicy: { ...config.connectorPolicy, connectorVersion: '1' } },
    { ...config, connectorPolicy: { ...config.connectorPolicy, outputFields: { title: 'score' } } },
    { ...config, connectorPolicy: { ...config.connectorPolicy, inputFields: { subject: 'private' } } },
    { ...config, connectorPolicy: { ...config.connectorPolicy, outputFields: { count: 'result[0].score' } } },
    { ...config, connectorPolicy: { ...config.connectorPolicy, headers: { Authorization: 'secret' } } },
    { ...config, boundConnectorHash: 'client-assertion' }
  ])('拒绝未知连接配置、越权映射和非法摘要', value => expect(() => readWorkflowConnector(value)).toThrow());
  it('显式挂起业务码优先于默认动作，异步不允许默认终止或跳转', () => {
    const connectorPolicy = { ...config.connectorPolicy, codePath: 'code', acceptedCodes: [200], rejectedCodes: [403] };
    for (const defaultCodeAction of [{ action: 'ignore' }, { action: 'terminate' }, { action: 'route', nextNodeKey: 'end' }]) {
      const value = { ...config, connectorPolicy: { ...connectorPolicy, defaultCodeAction } };
      expect(readWorkflowConnector(value)).toEqual(value);
      if (defaultCodeAction.action === 'ignore') expect(readWorkflowConnector(value, true)).toEqual(value);
      else expect(() => readWorkflowConnector(value, true)).toThrow();
    }
    for (const extra of [{ rejectedCodes: [200] }, { defaultCodeAction: { action: 'route' } },
      { defaultCodeAction: { action: 'apply' } }, { defaultCodeAction: { action: 'ignore', nextNodeKey: 'end' } }]) {
      expect(() => readWorkflowConnector({ ...config, connectorPolicy: { ...connectorPolicy, ...extra } })).toThrow();
    }
  });
  it('同步返回码跳转保留目标并拒绝动作重叠或异步执行', () => {
    const connectorPolicy = { ...config.connectorPolicy, codePath: 'code', acceptedCodes: [0], routeCodes: [{ code: 409, nextNodeKey: 'finish' }] };
    expect(readWorkflowConnector({ ...config, connectorPolicy }).connectorPolicy).toEqual(connectorPolicy);
    expect(() => readWorkflowConnector({ ...config, connectorPolicy }, true)).toThrow();
    for (const extra of [{ ignoredCodes: [409] }, { terminateCodes: [409] }, { routeCodes: [] },
      { routeCodes: [{ code: 409, nextNodeKey: '' }] }, { routeCodes: [{ code: 0, nextNodeKey: 'end' }] }]) {
      expect(() => readWorkflowConnector({ ...config, connectorPolicy: { ...connectorPolicy, ...extra } })).toThrow();
    }
  });
  it('只有同步节点可按业务码驳回，且各组不能重叠', () => {
    const connectorPolicy = { ...config.connectorPolicy, codePath: 'code', acceptedCodes: [0], ignoredCodes: [409], terminateCodes: [451] };
    expect(readWorkflowConnector({ ...config, connectorPolicy }).connectorPolicy).toEqual(connectorPolicy);
    expect(() => readWorkflowConnector({ ...config, connectorPolicy }, true)).toThrow();
    expect(() => readWorkflowConnector({ ...config, connectorPolicy: { ...connectorPolicy, terminateCodes: [409] } })).toThrow();
  });
  it('同步、异步节点保留业务头、嵌套返回字段、超时和业务码', () => {
    const policy = { ...config.connectorPolicy, timeoutSeconds: 4, codePath: 'meta.code', acceptedCodes: [0, 200], ignoredCodes: [409],
      inputConstants: { 'header.X-Workflow-Tag': 'alpha' }, outputFields: { count: 'data.user.score' } };
    for (const type of [6, 11]) {
      const tree = { id: 'start', type: 0, childNode: { id: 'call', type, ...config, connectorPolicy: policy, childNode: null } };
      expect(toWorkflowVue3Tree(fromWorkflowVue3Tree(tree))).toMatchObject(tree);
    }
  });
  it.each([
    { ignoredCodes: [409] }, { codePath: 'code', acceptedCodes: [0], ignoredCodes: [0] },
    { codePath: 'code', acceptedCodes: [0], ignoredCodes: [409, 409] },
    { codePath: 'code', acceptedCodes: [0], ignoredCodes: [] },
    { timeoutSeconds: 121 }, { timeoutSeconds: 0 }, { timeoutSeconds: 1.5 }, { codePath: 'code' }, { acceptedCodes: [0] },
    { codePath: 'data.code', acceptedCodes: [0, 0] }, { codePath: 'data.code', acceptedCodes: ['0'] },
    { outputFields: { count: 'data..score' } }, { outputFields: { count: 'data.constructor.score' } },
    { inputConstants: { 'header.Authorization': 'secret' } }, { inputConstants: { 'header.X-Workflow-Tag': 'a\nb' } },
    { inputFields: { 'header.X-Forwarded-For': 'title' } }
  ])('阻止不明确的返回路径、业务码和不受控的请求头 %j', extra => {
    expect(() => readWorkflowConnector({ ...config, connectorPolicy: { ...config.connectorPolicy, ...extra } })).toThrow();
  });
  it('回显保留服务器绑定摘要，但普通地址配置仍失败关闭', () => {
    const value = { ...config, boundConnectorHash: 'a'.repeat(64) }; expect(readWorkflowConnector(value)).toEqual(value);
    expect(() => fromWorkflowVue3Tree({ id: 'start', type: 0, childNode: { id: 'call', type: 6, ...config, url: 'https://example.org', childNode: null } })).toThrow();
  });
});

it('异步连接器与消费者依赖在树和协议之间无损往返', () => {
  const tree = { id: 'start', type: 0, childNode: { id: 'call', type: 11, ...config,
    childNode: { id: 'consumer', type: 22, awaitActivityNodeKeys: ['call'], childNode: null } } };
  const draft = fromWorkflowVue3Tree(tree);
  expect(draft.nodes.find(node => node.nodeKey === 'call')?.nodeTypeKey).toBe('integration.async_trigger');
  expect(draft.nodes.find(node => node.nodeKey === 'consumer')).toMatchObject({ awaitActivityNodeKeys: ['call'], config: { nextNodeKeys: ['end'] } });
  expect(draft.nodes.find(node => node.nodeKey === 'consumer')?.config).not.toHaveProperty('awaitActivityNodeKeys');
  expect(toWorkflowVue3Tree(draft)).toMatchObject(tree);
  for (const keys of [['call', 'call'], ['bad key'], Array.from({ length: 17 }, (_, index) => `call${index}`), 'call']) {
    expect(() => fromWorkflowVue3Tree({ ...tree, childNode: { ...tree.childNode, awaitActivityNodeKeys: keys } })).toThrow();
  }
});

it('结束边界的导入依赖无损保存，不能把边界元数据藏在普通节点', () => {
  const tree = { id: 'start', type: 0, boundaryAwaitActivityNodeKeys: { end: ['call'] },
    childNode: { id: 'call', type: 11, ...config, childNode: null } };
  const draft = fromWorkflowVue3Tree(tree);
  expect(draft.nodes.find(node => node.nodeKey === 'end')).toMatchObject({ awaitActivityNodeKeys: ['call'] });
  expect(toWorkflowVue3Tree(draft)).toMatchObject(tree);
  expect(() => fromWorkflowVue3Tree({ ...tree, childNode: { ...tree.childNode, boundaryAwaitActivityNodeKeys: { end: ['call'] } } })).toThrow();
  expect(() => fromWorkflowVue3Tree({ ...tree, boundaryAwaitActivityNodeKeys: { call: ['call'] } })).toThrow();
});
