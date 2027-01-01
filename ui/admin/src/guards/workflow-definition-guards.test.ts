import { describe, expect, it } from 'vitest';
import { workflowDefinitionCatalog, workflowDefinitionVersion } from '../test/workflow-definition-fixtures';
import { workflowPublicationMatches } from './workflow-definition-guards';

const fields = ['title', 'other'].map(fieldKey => ({ fieldKey, fieldTypeKey: 'text' as const, required: true, constraints: {} }));
const version = workflowDefinitionVersion();
const hash = 'a'.repeat(64);

function matches(nodeTypeKey: string, config: Record<string, unknown>, compiled: Record<string, unknown>) {
  const node = { nodeKey: 'step', nodeSchemaVersion: 1, nodeTypeKey, config };
  const draft = { schemaVersion: 1, nodes: [node] };
  const catalog = { ...workflowDefinitionCatalog, nodeTypes: [{
    ...workflowDefinitionCatalog.nodeTypes[0]!, nodeTypeKey, supportsFieldPolicies: nodeTypeKey !== 'business.command'
  }] };
  const canonicalJson = JSON.stringify({ ...draft, nodes: [{ ...node, config: compiled }] });
  return workflowPublicationMatches({ ...version, canonicalJson }, draft, catalog, fields);
}

describe('工作流发布回执', () => {
  it('发布核对按节点覆盖全局默认，不能把人工字段共享给抄送或扩大授权', () => {
    const node = (nodeTypeKey: string, config: Record<string, unknown>) => ({ nodeKey: nodeTypeKey, nodeTypeKey, nodeSchemaVersion: 1, config });
    const catalog = { ...workflowDefinitionCatalog, nodeTypes: [...workflowDefinitionCatalog.nodeTypes,
      { ...workflowDefinitionCatalog.nodeTypes[0]!, nodeTypeKey: 'notify.cc', supportsFieldPolicies: true }] };
    const draft = { schemaVersion: 1, nodes: [node('start', { humanFieldDefaults: { title: 'readOnly', other: 'hidden' },
      ccFieldDefaults: { other: 'readOnly' } }), node('human.approval', { fieldPolicies: { title: 'editable' } }), node('notify.cc', {})] };
    const verify = (access: string, shared: string) => workflowPublicationMatches({ ...version, canonicalJson: JSON.stringify({
      schemaVersion: 1, nodes: [node('start', {}), node('human.approval', { fieldPolicies: { title: 'editable', other: access } }),
        node('notify.cc', { fieldPolicies: { title: shared, other: 'readOnly' } })] }) }, draft, catalog, fields);
    expect(verify('hidden', 'hidden')).toBe(true);
    expect(verify('editable', 'hidden')).toBe(false);
    expect(verify('hidden', 'readOnly')).toBe(false);
  });

  it('同步监听只接受原顺序的真实连接器，拒绝换名、改出口或改写权限', () => {
    const catalog = { ...workflowDefinitionCatalog, nodeTypes: [...workflowDefinitionCatalog.nodeTypes,
      { ...workflowDefinitionCatalog.nodeTypes[0]!, nodeTypeKey: 'integration.trigger', supportsFieldPolicies: true }] };
    const connectorPolicy = { connectorKey: 'demo', connectorVersion: 1, inputFields: { name: 'title' }, outputFields: {} };
    const listener = { listenerKey: 'check', eventKey: 'continued', actionKey: 'connector.sync', actionVersion: 1,
      connector: { connectorPolicy, fieldPolicies: { title: 'readOnly' } } };
    const review = { nodeKey: 'review', nodeTypeKey: 'human.approval', nodeSchemaVersion: 1 };
    const draft = { schemaVersion: 1, nodes: [{ ...review, config: { nextNodeKeys: ['end'],
      listeners: [listener, { ...listener, listenerKey: 'disabled', enabled: false }] } }] };
    const key = 'sync.' + 'b'.repeat(64);
    const verify = (patch: Record<string, unknown>) => workflowPublicationMatches({ ...version, canonicalJson: JSON.stringify({
      schemaVersion: 1, nodes: [{ ...review, config: { nextNodeKeys: [key], fieldPolicies: { title: 'required', other: 'required' } } },
      { nodeKey: key, nodeTypeKey: 'integration.trigger', nodeSchemaVersion: 1, config: { connectorPolicy, nodeName: 'check',
        boundConnectorHash: hash, nextNodeKeys: ['end'], fieldPolicies: { title: 'readOnly', other: 'hidden' }, ...patch } }] }) }, draft, catalog, fields);
    expect(verify({})).toBe(true);
    for (const patch of [{ nodeName: 'disabled' }, { nextNodeKeys: ['different'] }, { boundConnectorHash: 'bad' },
      { fieldPolicies: { title: 'editable', other: 'hidden' } }]) expect(verify(patch)).toBe(false);
  });

  it('抄送保留显式只读授权，其余必填和可选字段都必须隐藏', () => {
    const config = { fieldPolicies: { title: 'readOnly' } };
    expect(matches('notify.cc', config, { fieldPolicies: { title: 'readOnly', other: 'hidden' } })).toBe(true);
    expect(matches('notify.cc', {}, { fieldPolicies: { title: 'hidden', other: 'hidden' } })).toBe(true);
    expect(matches('notify.cc', config, { fieldPolicies: { title: 'readOnly', other: 'readOnly' } })).toBe(false);
    expect(matches('notify.cc', config, { fieldPolicies: { title: 'editable', other: 'hidden' } })).toBe(false);
  });

  it.each(['data.modify', 'data.clear'])('%s 保留显式权限，未配置的必填字段默认隐藏', type => {
    const config = { fieldPolicies: { title: 'editable' } };
    expect(matches(type, config, { fieldPolicies: { title: 'editable', other: 'hidden' } })).toBe(true);
    expect(matches(type, config, { fieldPolicies: { title: 'editable', other: 'required' } })).toBe(false);
  });

  it.each(['integration.trigger', 'integration.async_trigger'])('%s 必须绑定合法摘要，禁止改写映射或扩大字段权限', type => {
    const connectorPolicy = { connectorKey: 'demo', connectorVersion: 1, inputFields: { name: 'title' }, outputFields: {} };
    const config = { connectorPolicy, fieldPolicies: { title: 'readOnly' } };
    const compiled = { connectorPolicy, fieldPolicies: { title: 'readOnly', other: 'hidden' }, boundConnectorHash: hash };
    expect(matches(type, config, compiled)).toBe(true);
    expect(matches(type, config, { ...compiled, boundConnectorHash: undefined })).toBe(false);
    expect(matches(type, config, { ...compiled, boundConnectorHash: 'bad' })).toBe(false);
    expect(matches(type, config, { ...compiled, connectorPolicy: { ...connectorPolicy, inputFields: {} } })).toBe(false);
    expect(matches(type, config, { ...compiled, fieldPolicies: { title: 'editable', other: 'hidden' } })).toBe(false);
  });

  it('业务操作仅接受目录摘要，绑定、动作版本及附加字段不允许漂移', () => {
    const policy = { actionKey: 'business.apply', actionVersion: 1 };
    const config = { businessCommandPolicy: policy };
    const compiled = { ...config, boundBusinessActionHash: hash };
    expect(matches('business.command', config, compiled)).toBe(true);
    expect(matches('business.command', config, config)).toBe(false);
    expect(matches('business.command', compiled, { ...compiled, boundBusinessActionHash: 'b'.repeat(64) })).toBe(false);
    expect(matches('business.command', config, { ...compiled, businessCommandPolicy: { ...policy, actionVersion: 2 } })).toBe(false);
    expect(matches('business.command', config, { ...compiled, extra: true })).toBe(false);
  });

  it('子流程绑定应指向原始版本，且必须带有完整合法的执行预算', () => {
    const config = { subprocessPolicy: { definitionVersionId: version.id, inputFields: {}, outputFields: {} }, fieldPolicies: {} };
    const bound = { definitionVersionId: version.id, formVersionId: version.formVersionId, definitionHash: hash,
      formHash: hash, maximumDepth: 1, activityBudget: 64, hasHumanApproval: true };
    const compiled = { ...config, boundSubprocess: bound, fieldPolicies: { title: 'required', other: 'required' } };
    expect(matches('process.subprocess', config, compiled)).toBe(true);
    for (const patch of [{ definitionVersionId: version.definitionId }, { maximumDepth: 9 }, { formHash: 'bad' }]) {
      expect(matches('process.subprocess', config, { ...compiled, boundSubprocess: { ...bound, ...patch } })).toBe(false);
    }
  });
});
